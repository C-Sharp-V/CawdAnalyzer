namespace CSharpV.Cawd.Analyzer.Test;

using System;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using CSharpV.Cawd.Interface;

// Serves one client on a real named pipe: reads its request, then runs a script that writes the answer.
internal sealed class FakeCompiler : IAsyncDisposable
{
    #region Init
    public FakeCompiler(string pipeName, Func<Stream, BufferBlock, Task> script)
    {
        Server = new(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, Constants.PipeSize, Constants.PipeSize);
        Script = script;
        RunTask = RunAsync();
    }
    #endregion

    #region Properties
    public BufferBlock Request { get; private set; } = BufferBlock.Default;

    public bool IsRequestRead { get; private set; }

    public bool IsDisconnected { get; private set; }
    #endregion

    public static async Task WriteNotificationAsync(Stream pipe, Notification notification)
        => await WriteAsync(pipe, DataExchange.GetNotificationBytes(notification)).ConfigureAwait(false);

    public static async Task WriteCodeAsync(Stream pipe, int code)
        => await WriteAsync(pipe, BitConverter.GetBytes(code)).ConfigureAwait(false);

    public static async Task WriteAsync(Stream pipe, byte[] bytes)
    {
        await pipe.WriteAsync(bytes).ConfigureAwait(false);
        await pipe.FlushAsync().ConfigureAwait(false);
    }

    public static byte[] GetResultBytes(VerificationResult result, BufferBlock request)
        => DataExchange.GetVerificationResultBytes(result with { CompilationId = request.CompilationId }, truncate: false);

    // Writes Received, then Ready and the result in a single write, as the compiler does.
    public static Func<Stream, BufferBlock, Task> Answer(VerificationResult result)
        => async (pipe, request) =>
        {
            await WriteNotificationAsync(pipe, Notification.Received).ConfigureAwait(false);
            await WriteAsync(pipe, [.. DataExchange.GetNotificationBytes(Notification.Ready), .. GetResultBytes(result, request)]).ConfigureAwait(false);
        };

    // Writes Received and Ready, then bytes in place of the result, and closes the pipe.
    public static Func<Stream, BufferBlock, Task> AnswerBytes(Func<BufferBlock, byte[]> getBytes)
        => async (pipe, request) =>
        {
            await WriteNotificationAsync(pipe, Notification.Received).ConfigureAwait(false);
            await WriteNotificationAsync(pipe, Notification.Ready).ConfigureAwait(false);
            await WriteAsync(pipe, getBytes(request)).ConfigureAwait(false);
            await pipe.DisposeAsync().ConfigureAwait(false);
        };

    public async ValueTask DisposeAsync()
    {
        try
        {
            await RunTask.WaitAsync(Sample.WaitTimeout).ConfigureAwait(false);
        }
        catch (Exception args) when (args is IOException or TimeoutException or ObjectDisposedException or OperationCanceledException or InvalidOperationException)
        {
        }

        await Server.DisposeAsync().ConfigureAwait(false);
    }

    private async Task RunAsync()
    {
        using CancellationTokenSource TimeoutSource = new(Sample.WaitTimeout);
        await Server.WaitForConnectionAsync(TimeoutSource.Token).ConfigureAwait(false);

        Request = await ReadRequestAsync(Server).ConfigureAwait(false);
        IsRequestRead = true;

        try
        {
            await Script(Server, Request).ConfigureAwait(false);
            await WaitForDisconnectAsync(Server).ConfigureAwait(false);
        }
        finally
        {
            IsDisconnected = true;
        }
    }

    private static async Task WaitForDisconnectAsync(Stream pipe)
    {
        byte[] Buffer = new byte[1];

        try
        {
            while (await pipe.ReadAsync(Buffer).ConfigureAwait(false) > 0)
            {
            }
        }
        catch (Exception args) when (args is IOException or ObjectDisposedException)
        {
        }
    }

    private static async Task<BufferBlock> ReadRequestAsync(Stream pipe)
    {
        byte[] Header = new byte[Constants.FrameHeaderSize];
        await pipe.ReadExactlyAsync(Header).ConfigureAwait(false);

        if (!DataExchange.TryGetFrameLength(Header, isRequest: true, out int Length))
            throw new InvalidDataException("The request has an invalid length.");

        byte[] Frame = new byte[Constants.FrameHeaderSize + Length];
        Header.CopyTo(Frame, 0);
        await pipe.ReadExactlyAsync(Frame.AsMemory(Constants.FrameHeaderSize)).ConfigureAwait(false);

        return DataExchange.ToBufferBlock(Frame);
    }

    private readonly NamedPipeServerStream Server;
    private readonly Func<Stream, BufferBlock, Task> Script;
    private readonly Task RunTask;
}
