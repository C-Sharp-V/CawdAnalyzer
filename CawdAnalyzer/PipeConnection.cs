namespace CSharpV.Cawd.Analyzer;

using System;
using System.IO;
using System.IO.Pipes;
using System.Threading.Tasks;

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
    /// Writes bytes to the pipe.
    /// </summary>
    /// <param name="buffer">The bytes to write.</param>
    /// <returns><see langword="true"/> if the bytes were written; otherwise, <see langword="false"/>.</returns>
    public bool TryWrite(byte[] buffer)
    {
        try
        {
            Pipe.Write(buffer, 0, buffer.Length);
            return true;
        }
        catch (Exception args) when (IsPipeFailure(args))
        {
            return false;
        }
    }

    /// <summary>
    /// Reads bytes from the pipe until a buffer is full. After a read that expired, the connection can only be disposed.
    /// </summary>
    /// <param name="buffer">The buffer to fill.</param>
    /// <param name="checkInterval">The interval between two checks of <paramref name="isExpired"/>.</param>
    /// <param name="isExpired">The function that checks whether to abandon the read.</param>
    public ReadOutcome Read(byte[] buffer, TimeSpan checkInterval, Func<bool> isExpired)
    {
        int Offset = 0;

        try
        {
            while (Offset < buffer.Length)
            {
                Task<int> ReadTask = Pipe.ReadAsync(buffer, Offset, buffer.Length - Offset);

                while (Task.WaitAny([ReadTask], checkInterval) < 0)
                    if (isExpired())
                        return ReadOutcome.Expired;

                int Count = ReadTask.GetAwaiter().GetResult();

                if (Count == 0)
                    return ReadOutcome.Closed;

                Offset += Count;
            }

            return ReadOutcome.Complete;
        }
        catch (Exception args) when (IsPipeFailure(args))
        {
            return ReadOutcome.Closed;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
        => Pipe.Dispose();

    private static bool IsPipeFailure(Exception exception)
        => exception is IOException or ObjectDisposedException or OperationCanceledException;

    private readonly NamedPipeClientStream Pipe;
}
