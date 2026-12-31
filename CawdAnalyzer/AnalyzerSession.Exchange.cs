namespace CSharpV.Cawd.Analyzer;

using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Threading;
using CSharpV.Cawd.Interface;
using CSharpV.StrykerTools;

/// <content>
/// Contains the exchange with the compiler.
/// </content>
internal sealed partial class AnalyzerSession
{
    private const int NotificationSize = 4;

    private PipeConnection? FindPipe(int pipeCount)
    {
        Stopwatch Watch = Stopwatch.StartNew();
        PipeConnection? Connection = TryOpenAnyPipe(pipeCount);

        while (Connection is null && !Watch.IsTimedOut(host.PipeTimeout))
        {
            Thread.Sleep(host.RetryDelay);
            Connection = TryOpenAnyPipe(pipeCount);
        }

        return Connection;
    }

    private PipeConnection? TryOpenAnyPipe(int pipeCount)
    {
        PipeConnection? Connection = null;

        for (int i = 0; i < pipeCount && Connection is null; i++)
            Connection = PipeConnection.TryOpen(host.GetPipeName(i));

        return Connection;
    }

    // Returns Idle or Stop.
    private SessionState Exchange(PipeConnection connection, VerificationRequest request)
    {
        SessionState NextState = RequestVerification(connection, request);

        if (NextState != SessionState.ReceivingResult)
            return NextState;

        EnterState(SessionState.ReceivingResult);

        if (TryReceiveFrame(connection, out byte[] Frame))
        {
            // The state differs from ReceivingResult only for activity while the result is stored, which no test can arrange.
            _ = Always.Do(() => EnterState(SessionState.GotResult));
            StoreResult(Frame, request);
        }

        return SessionState.Idle;
    }

    // Returns ReceivingResult, Idle or Stop. SendingRequest and WaitingForReceived are a single wait for the cancellation, which counts from entering SendingRequest.
    private SessionState RequestVerification(PipeConnection connection, VerificationRequest request)
    {
        EnterState(SessionState.SendingRequest);
        Stopwatch Watch = Stopwatch.StartNew();
        long InitialCount = GetActivityCount();

        bool IsCanceled()
        {
            return Watch.IsTimedOut(host.CancellationTimeout) && GetActivityCount() > InitialCount;
        }

        if (connection.Write(request.Frame, host.RetryDelay, IsCanceled) != TransferOutcome.Complete)
            return SessionState.Idle;

        EnterState(SessionState.WaitingForReceived);
        SessionState NextState = WaitForReceived(connection, IsCanceled);

        if (NextState == SessionState.WaitingForVerification)
        {
            EnterState(SessionState.WaitingForVerification);
            NextState = WaitForReady(connection);
        }

        return NextState;
    }

    // There is no timeout unless the user is active.
    private SessionState WaitForReceived(PipeConnection connection, Func<bool> isCanceled)
    {
        TransferOutcome Outcome = ReadNotification(connection, isCanceled, out Notification Decoded);

        return Outcome == TransferOutcome.Complete
            ? Decoded is Notification.Received or Notification.Busy ? SessionState.WaitingForVerification : SessionState.Stop
            : SessionState.Idle;
    }

    // The timeout counts from the previous notification.
    private SessionState WaitForReady(PipeConnection connection)
    {
        while (true)
        {
            Stopwatch Watch = Stopwatch.StartNew();
            TransferOutcome Outcome = ReadNotification(connection, () => Watch.IsTimedOut(host.BusyTimeout), out Notification Decoded);

            if (Outcome != TransferOutcome.Complete)
                return SessionState.Idle;

            if (Decoded != Notification.Busy)
                return Decoded == Notification.Ready ? SessionState.ReceivingResult : SessionState.Stop;
        }
    }

    // A code that TryGetNotification doesn't know is decoded as None.
    private TransferOutcome ReadNotification(PipeConnection connection, Func<bool> isExpired, out Notification notification)
    {
        byte[] Buffer = new byte[NotificationSize];
        TransferOutcome Outcome = connection.Read(Buffer, host.RetryDelay, isExpired);
        _ = DataExchange.TryGetNotification(Buffer, out notification);

        return Outcome;
    }

    // The buffer grows as the bytes arrive, rather than being allocated with the length of the frame, so that a corrupted length doesn't cause a large allocation.
    private bool TryReceiveFrame(PipeConnection connection, out byte[] frame)
    {
        Stopwatch Watch = Stopwatch.StartNew();
        frame = new byte[Constants.FrameHeaderSize];

        // With true for isRequest, only the frames shorter than a request header would be rejected, and no valid result is that short.
        // Returning true with only the header would change nothing: it can't be read as a result, which is then ignored.
        if (!TryReadParts(connection, frame, 0, Watch) || !DataExchange.TryGetFrameLength(frame, isRequest: Always.False, out int Length))
            return Always.False;

        int FrameSize = Constants.FrameHeaderSize + Length;

        while (frame.Length < FrameSize)
        {
            int Position = frame.Length;
            Array.Resize(ref frame, (int)Math.Min(FrameSize, Math.Max(Constants.PipeSize, 2L * Position)));

            if (!TryReadParts(connection, frame, Position, Watch))
                return false;
        }

        return true;
    }

    // Fills the buffer from a position. The timeout counts from the Ready notification, then from each part.
    private bool TryReadParts(PipeConnection connection, byte[] buffer, int position, Stopwatch watch)
    {
        while (position < buffer.Length)
        {
            if (connection.ReadPart(buffer, position, buffer.Length - position, host.RetryDelay, () => watch.IsTimedOut(host.TransferTimeout), out int ReadCount) != TransferOutcome.Complete)
                return false;

            position += ReadCount;
            watch.Restart();
        }

        return true;
    }

    private void StoreResult(byte[] frame, VerificationRequest request)
    {
        VerificationResult Result = ToVerificationResult(frame);

        if (Result.CompilationId != request.CompilationId)
            return;

        if (Result.Status is VerificationStatus.Verified or VerificationStatus.VerificationErrors or VerificationStatus.Unsupported)
            StoreErrors(request, ErrorFactory.Create(Result, request.Trees));
    }

    // A result that can't be read is replaced with an empty result, which has no valid compilation ID.
    private static VerificationResult ToVerificationResult(byte[] frame)
    {
        try
        {
            return DataExchange.ToVerificationResult(frame);
        }
        catch (InvalidDataException)
        {
            return VerificationResult.Empty;
        }
    }

    // The result is discarded if the project is no longer the last one for which there was activity.
    private void StoreErrors(VerificationRequest request, ImmutableArray<StoredError> errors)
    {
        lock (Lock)
            if (LastKey == request.Key && EntryTable.TryGetValue(request.Key, out ProjectEntry? Entry))
                Entry.Errors = LastInput is null ? errors : RemoveChanged(errors, LastInput.Compilation);
    }

    private long GetActivityCount()
    {
        lock (Lock)
            return ActivityCount;
    }
}
