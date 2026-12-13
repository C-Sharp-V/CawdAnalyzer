namespace CSharpV.Cawd.Analyzer.Test;

using System;
using System.IO.Pipes;
using System.Linq;
using System.Threading.Tasks;
using CSharpV.Cawd.Interface;
using NUnit.Framework;

[TestFixture]
internal sealed class PipeConnectionTests
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(10);

    [Test]
    public void TestMissingPipe()
    {
        using PipeConnection? Connection = PipeConnection.TryOpen(CreateName());

        Assert.That(Connection, Is.Null);
    }

    [Test]
    public void TestPipeInUse()
    {
        string Name = CreateName();
        using NamedPipeServerStream Server = CreateServer(Name);
        using PipeConnection? First = PipeConnection.TryOpen(Name);
        using PipeConnection? Second = PipeConnection.TryOpen(Name);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(First, Is.Not.Null);
        Assert.That(Second, Is.Null);
    }

    // The server doesn't accept a client that writes.
    [Test]
    public void TestAccessDenied()
    {
        string Name = CreateName();
        using NamedPipeServerStream Server = new(Name, PipeDirection.Out, 1);
        using PipeConnection? Connection = PipeConnection.TryOpen(Name);

        Assert.That(Connection, Is.Null);
    }

    [Test]
    public void TestInvalidName()
    {
        using PipeConnection? Connection = PipeConnection.TryOpen(new string('x', 300));

        Assert.That(Connection, Is.Null);
    }

    [Test]
    public void TestWriteToClosedPipe()
    {
        string Name = CreateName();
        using NamedPipeServerStream Server = CreateServer(Name);
        using PipeConnection? Connection = PipeConnection.TryOpen(Name);

        Server.Dispose();

        Assert.That(Connection?.Write([1], CheckInterval, () => false), Is.EqualTo(TransferOutcome.Closed));
    }

    // The server doesn't read: the bytes that don't fit in the buffer of the pipe can't be written.
    [Test]
    public void TestWriteExpired()
    {
        string Name = CreateName();
        using NamedPipeServerStream Server = CreateServer(Name);
        using PipeConnection? Connection = PipeConnection.TryOpen(Name);

        Assert.That(Connection?.Write(new byte[Constants.PipeSize * 3], CheckInterval, () => true), Is.EqualTo(TransferOutcome.Expired));
    }

    // The bytes are written in several blocks, as the server reads them.
    [Test]
    public async Task TestWriteInBlocks()
    {
        string Name = CreateName();
        byte[] Buffer = [.. Enumerable.Range(0, Constants.PipeSize * 3).Select(p => (byte)p)];
        byte[] Received = new byte[Buffer.Length];
        using NamedPipeServerStream Server = CreateServer(Name);
        using PipeConnection? Connection = PipeConnection.TryOpen(Name);

        await Server.WaitForConnectionAsync().ConfigureAwait(false);
        Task ReadTask = Server.ReadExactlyAsync(Received).AsTask();
        TransferOutcome? Outcome = Connection?.Write(Buffer, CheckInterval, () => false);
        await ReadTask.WaitAsync(Sample.WaitTimeout).ConfigureAwait(false);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Outcome, Is.EqualTo(TransferOutcome.Complete));
        Assert.That(Received, Is.EqualTo(Buffer));
    }

    [Test]
    public void TestReadPartFromClosedPipe()
    {
        string Name = CreateName();
        using NamedPipeServerStream Server = CreateServer(Name);
        using PipeConnection? Connection = PipeConnection.TryOpen(Name);
        int ReadCount = -1;

        Server.Dispose();
        TransferOutcome? Outcome = Connection?.ReadPart(new byte[4], 0, 4, CheckInterval, () => false, out ReadCount);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Outcome, Is.EqualTo(TransferOutcome.Closed));
        Assert.That(ReadCount, Is.Zero);
    }

    // A part is complete as soon as some bytes are read, and they are stored at the offset.
    [Test]
    public async Task TestReadPart()
    {
        string Name = CreateName();
        byte[] Buffer = new byte[6];
        byte[] Sent = [1, 2];
        using NamedPipeServerStream Server = CreateServer(Name);
        using PipeConnection? Connection = PipeConnection.TryOpen(Name);
        int ReadCount = 0;

        // The pipe has no buffer: the write is complete only once the client reads.
        await Server.WaitForConnectionAsync().ConfigureAwait(false);
        Task WriteTask = Server.WriteAsync(Sent).AsTask();
        TransferOutcome? Outcome = Connection?.ReadPart(Buffer, 2, 4, CheckInterval, () => false, out ReadCount);
        await WriteTask.WaitAsync(Sample.WaitTimeout).ConfigureAwait(false);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Outcome, Is.EqualTo(TransferOutcome.Complete));
        Assert.That(ReadCount, Is.EqualTo(2));
        Assert.That(Buffer, Is.EqualTo([0, 0, 1, 2, 0, 0]));
    }

    [Test]
    public void TestReadFromClosedPipe()
    {
        string Name = CreateName();
        using NamedPipeServerStream Server = CreateServer(Name);
        using PipeConnection? Connection = PipeConnection.TryOpen(Name);

        Server.Dispose();

        Assert.That(Connection?.Read(new byte[1], CheckInterval, () => false), Is.EqualTo(TransferOutcome.Closed));
    }

#pragma warning disable IDISP016 // Don't use disposed instance: the test checks what a read returns after the dispose.
    [Test]
    public void TestReadAfterDispose()
    {
        string Name = CreateName();
        using NamedPipeServerStream Server = CreateServer(Name);
        PipeConnection? Connection = PipeConnection.TryOpen(Name);

        Connection?.Dispose();

        Assert.That(Connection?.Read(new byte[1], CheckInterval, () => false), Is.EqualTo(TransferOutcome.Closed));
    }
#pragma warning restore IDISP016

    [Test]
    public void TestDisposeDuringRead()
    {
        string Name = CreateName();
        using NamedPipeServerStream Server = CreateServer(Name);
        using PipeConnection? Connection = PipeConnection.TryOpen(Name);

        bool DisposeConnection()
        {
            Connection?.Dispose();
            return false;
        }

        Assert.That(Connection?.Read(new byte[1], CheckInterval, DisposeConnection), Is.EqualTo(TransferOutcome.Closed));
    }

    // An exception that is not a failure of the pipe is not hidden.
    [Test]
    public void TestUnexpectedException()
    {
        string Name = CreateName();
        using NamedPipeServerStream Server = CreateServer(Name);
        using PipeConnection? Connection = PipeConnection.TryOpen(Name);

        Assert.That(() => Connection?.Read(new byte[1], CheckInterval, () => throw new InvalidOperationException()), Throws.InvalidOperationException);
    }

    [Test]
    public void TestExpired()
    {
        string Name = CreateName();
        using NamedPipeServerStream Server = CreateServer(Name);
        using PipeConnection? Connection = PipeConnection.TryOpen(Name);

        Assert.That(Connection?.Read(new byte[1], CheckInterval, () => true), Is.EqualTo(TransferOutcome.Expired));
    }

    // The bytes arrive in several parts.
    [Test]
    public void TestPartialReads()
    {
        string Name = CreateName();
        byte[] Buffer = new byte[4];
        using NamedPipeServerStream Server = CreateServer(Name);
        using PipeConnection? Connection = PipeConnection.TryOpen(Name);
        byte NextValue = 1;

        Server.WaitForConnection();

        bool WriteNext()
        {
            Server.WriteByte(NextValue++);
            Server.Flush();
            return false;
        }

        TransferOutcome? Outcome = Connection?.Read(Buffer, CheckInterval, WriteNext);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Outcome, Is.EqualTo(TransferOutcome.Complete));
        Assert.That(Buffer, Is.EqualTo([1, 2, 3, 4]));
    }

    private static string CreateName()
        => $"CawdAnalyzer.Test-{Guid.NewGuid():N}";

    private static NamedPipeServerStream CreateServer(string name)
        => new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
}
