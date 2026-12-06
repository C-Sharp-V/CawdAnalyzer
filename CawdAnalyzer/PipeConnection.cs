namespace CSharpV.Cawd.Analyzer;

using System;
using System.IO;
using System.IO.Pipes;
using System.Threading.Tasks;
using CSharpV.Cawd.Interface;

/// <summary>
/// Represents the client end of a pipe of the CAWD compiler.
/// </summary>
internal sealed class PipeConnection : IDisposable
{
    #region Init
    private PipeConnection(NamedPipeClientStream pipe)
    {
        Pipe = pipe;
    }
    #endregion

    /// <summary>
    /// Opens a pipe, with no wait. A pipe that doesn't exist, or whose single instance is connected to another client, can't be opened.
    /// </summary>
    /// <param name="pipeName">The name of the pipe.</param>
    /// <returns>The connection, or <see langword="null"/> if the pipe can't be opened.</returns>
    public static PipeConnection? TryOpen(string pipeName)
    {
        NamedPipeClientStream Pipe = new(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);

        // Stryker disable once Block : removing the catch block only removes the call to Dispose, which has no observable effect.
        try
        {
            Pipe.Connect(timeout: 0);
            return new PipeConnection(Pipe);
        }
        catch (Exception args) when (args is TimeoutException or IOException or UnauthorizedAccessException)
        {
            // Stryker disable once Statement : after a failed Connect, the stream holds no handle, so disposing it has no observable effect.
            Pipe.Dispose();
            return null;
        }
    }

    /// <summary>
    /// Writes bytes to the pipe, in blocks of at most <see cref="Constants.PipeSize"/> bytes. After a write that expired, the connection can only be disposed.
    /// </summary>
    /// <param name="buffer">The bytes to write.</param>
    /// <param name="checkInterval">The interval between two checks of <paramref name="isExpired"/>.</param>
    /// <param name="isExpired">The function that checks whether to abandon the write.</param>
    /// <returns>The outcome of the write.</returns>
    public TransferOutcome Write(byte[] buffer, TimeSpan checkInterval, Func<bool> isExpired)
    {
        int Offset = 0;

        try
        {
            while (Offset < buffer.Length)
            {
                int Count = Math.Min(buffer.Length - Offset, Constants.PipeSize);
                Task WriteTask = Pipe.WriteAsync(buffer, Offset, Count);

                if (!WaitForCompletion(WriteTask, checkInterval, isExpired))
                    return TransferOutcome.Expired;

                WriteTask.GetAwaiter().GetResult();
                Offset += Count;
            }

            return TransferOutcome.Complete;
        }
        catch (Exception args) when (IsPipeFailure(args))
        {
            return TransferOutcome.Closed;
        }
    }

    /// <summary>
    /// Reads bytes from the pipe until a buffer is full. After a read that expired, the connection can only be disposed.
    /// </summary>
    /// <param name="buffer">The buffer to fill.</param>
    /// <param name="checkInterval">The interval between two checks of <paramref name="isExpired"/>.</param>
    /// <param name="isExpired">The function that checks whether to abandon the read.</param>
    /// <returns>The outcome of the read.</returns>
    public TransferOutcome Read(byte[] buffer, TimeSpan checkInterval, Func<bool> isExpired)
    {
        int Offset = 0;

        while (Offset < buffer.Length)
        {
            TransferOutcome Outcome = ReadPart(buffer, Offset, buffer.Length - Offset, checkInterval, isExpired, out int ReadCount);

            if (Outcome != TransferOutcome.Complete)
                return Outcome;

            Offset += ReadCount;
        }

        return TransferOutcome.Complete;
    }

    /// <summary>
    /// Reads the bytes that are available in the pipe, waiting until there is at least one. After a read that expired, the connection can only be disposed.
    /// </summary>
    /// <param name="buffer">The buffer to fill.</param>
    /// <param name="offset">The position in <paramref name="buffer"/> of the first byte to read.</param>
    /// <param name="count">The maximum number of bytes to read, at least one.</param>
    /// <param name="checkInterval">The interval between two checks of <paramref name="isExpired"/>.</param>
    /// <param name="isExpired">The function that checks whether to abandon the read.</param>
    /// <param name="readCount">The number of bytes read when the method returns <see cref="TransferOutcome.Complete"/>; otherwise, 0.</param>
    /// <returns>The outcome of the read.</returns>
    public TransferOutcome ReadPart(byte[] buffer, int offset, int count, TimeSpan checkInterval, Func<bool> isExpired, out int readCount)
    {
        readCount = 0;

        try
        {
            Task<int> ReadTask = Pipe.ReadAsync(buffer, offset, count);

            if (!WaitForCompletion(ReadTask, checkInterval, isExpired))
                return TransferOutcome.Expired;

            readCount = ReadTask.GetAwaiter().GetResult();

            return readCount > 0 ? TransferOutcome.Complete : TransferOutcome.Closed;
        }
        catch (Exception args) when (IsPipeFailure(args))
        {
            return TransferOutcome.Closed;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
        => Pipe.Dispose();

    private static bool WaitForCompletion(Task task, TimeSpan checkInterval, Func<bool> isExpired)
    {
        while (Task.WaitAny([task], checkInterval) < 0)
            if (isExpired())
                return false;

        return true;
    }

    private static bool IsPipeFailure(Exception exception)
        => exception is IOException or ObjectDisposedException or OperationCanceledException;

    private readonly NamedPipeClientStream Pipe;
}
