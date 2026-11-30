namespace CSharpV.Cawd.Analyzer;

using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Threading;
using CSharpV.Cawd.Interface;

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

        // Stryker disable once Equality : < and <= differ only when the elapsed time equals the timeout to the tick, which no test can arrange.
        while (Connection is null && Watch.Elapsed < host.PipeTimeout)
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
        EnterState(SessionState.WaitingForReceived);
        SessionState NextState = WaitForReceived(connection);

        if (NextState == SessionState.WaitingForVerification)
        {
            EnterState(SessionState.WaitingForVerification);
            NextState = WaitForReady(connection);
        }

        if (NextState == SessionState.GotResult)
        {
            EnterState(SessionState.GotResult);
            ReceiveResult(connection, request);
            NextState = SessionState.Idle;
        }

        return NextState;
    }

    // There is no timeout unless the user is active.
    private SessionState WaitForReceived(PipeConnection connection)
    {
        Stopwatch Watch = Stopwatch.StartNew();
        long InitialCount = GetActivityCount();

        // Stryker disable once Equality : >= and > differ only when the elapsed time equals the timeout to the tick, which no test can arrange.
        ReadOutcome Outcome = ReadNotification(connection, () => Watch.Elapsed >= host.CancellationTimeout && GetActivityCount() > InitialCount, out Notification Decoded);

        return Outcome == ReadOutcome.Complete
            ? Decoded is Notification.Received or Notification.Busy ? SessionState.WaitingForVerification : SessionState.Stop
            : SessionState.Idle;
    }

    // The timeout counts from the previous notification.
    private SessionState WaitForReady(PipeConnection connection)
    {
        while (true)
        {
            Stopwatch Watch = Stopwatch.StartNew();

            // Stryker disable once Equality : >= and > differ only when the elapsed time equals the timeout to the tick, which no test can arrange.
            ReadOutcome Outcome = ReadNotification(connection, () => Watch.Elapsed >= host.BusyTimeout, out Notification Decoded);

            if (Outcome != ReadOutcome.Complete)
                return SessionState.Idle;

            if (Decoded != Notification.Busy)
                return Decoded == Notification.Ready ? SessionState.GotResult : SessionState.Stop;
        }
    }

    // A code that TryGetNotification doesn't know is decoded as None.
    private ReadOutcome ReadNotification(PipeConnection connection, Func<bool> isExpired, out Notification notification)
    {
        byte[] Buffer = new byte[NotificationSize];
        ReadOutcome Outcome = connection.Read(Buffer, host.RetryDelay, isExpired);
        _ = DataExchange.TryGetNotification(Buffer, out notification);

        return Outcome;
    }

    private void ReceiveResult(PipeConnection connection, VerificationRequest request)
    {
        VerificationResult Result = ReadResult(connection);

        if (Result.CompilationId != request.CompilationId)
            return;

        if (Result.Status is VerificationStatus.Verified or VerificationStatus.VerificationErrors)
            StoreErrors(request, ErrorFactory.Create(Result, request.Trees));
        else if (Result.Status == VerificationStatus.Unsupported)
            StoreErrors(request, []);
    }

    // A result that can't be read is replaced with an empty result, which has no valid compilation ID.
    private VerificationResult ReadResult(PipeConnection connection)
    {
        byte[] Header = new byte[Constants.FrameHeaderSize];

        // Stryker disable once Boolean : isRequest: true only rejects frames shorter than a request header, and no valid result is that short.
        if (connection.Read(Header, host.RetryDelay, () => false) != ReadOutcome.Complete || !DataExchange.TryGetFrameLength(Header, isRequest: false, out int Length))
            return VerificationResult.Empty;

        byte[] Content = new byte[Length];

        return connection.Read(Content, host.RetryDelay, () => false) == ReadOutcome.Complete
            ? ToVerificationResult([.. Header, .. Content])
            : VerificationResult.Empty;
    }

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
