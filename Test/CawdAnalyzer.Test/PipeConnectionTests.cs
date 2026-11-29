namespace CSharpV.Cawd.Analyzer.Test;

using System;
using System.IO.Pipes;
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
        NamedPipeServerStream Server = CreateServer(Name);
        using PipeConnection? Connection = PipeConnection.TryOpen(Name);

        Server.Dispose();

        Assert.That(Connection?.TryWrite([1]), Is.False);
    }

    [Test]
    public void TestReadFromClosedPipe()
    {
        string Name = CreateName();
        NamedPipeServerStream Server = CreateServer(Name);
        using PipeConnection? Connection = PipeConnection.TryOpen(Name);

        Server.Dispose();

        Assert.That(Connection?.Read(new byte[1], CheckInterval, () => false), Is.EqualTo(ReadOutcome.Closed));
    }

    [Test]
    public void TestReadAfterDispose()
    {
        string Name = CreateName();
        using NamedPipeServerStream Server = CreateServer(Name);
        PipeConnection? Connection = PipeConnection.TryOpen(Name);

        Connection?.Dispose();

        Assert.That(Connection?.Read(new byte[1], CheckInterval, () => false), Is.EqualTo(ReadOutcome.Closed));
    }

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

        Assert.That(Connection?.Read(new byte[1], CheckInterval, DisposeConnection), Is.EqualTo(ReadOutcome.Closed));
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

        Assert.That(Connection?.Read(new byte[1], CheckInterval, () => true), Is.EqualTo(ReadOutcome.Expired));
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

        ReadOutcome? Outcome = Connection?.Read(Buffer, CheckInterval, WriteNext);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Outcome, Is.EqualTo(ReadOutcome.Complete));
        Assert.That(Buffer, Is.EqualTo([1, 2, 3, 4]));
    }

    private static string CreateName()
        => $"CawdAnalyzer.Test-{Guid.NewGuid():N}";

    private static NamedPipeServerStream CreateServer(string name)
        => new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
}
