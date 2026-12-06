namespace CSharpV.Cawd.Analyzer.Test;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CSharpV.Cawd.Interface;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using NUnit.Framework;

[TestFixture]
internal sealed class LifeCycleTests
{
    private const string EditedText = $"{Sample.SourceText}// Comment.\n";

    private static readonly string LargeText = $"{Sample.SourceText}{Sample.CreateText(Constants.PipeSize * 3)}\n";

    [Test]
    public void TestStartingState()
    {
        TestSession Project = new(new TestCompilerHost { InactivityTimeout = Sample.WaitTimeout });

        SessionState InitialState = Project.Session.State;
        _ = Project.Call(Sample.SourceText);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(InitialState, Is.EqualTo(SessionState.Active));
        Assert.That(Project.Session.State, Is.EqualTo(SessionState.Active));
    }

    [Test]
    public async Task TestRequest()
    {
        TestSession Project = new();
        FakeCompiler Compiler = Project.StartCompiler(FakeCompiler.Answer(Sample.CreateResult()));

        await using (Compiler.ConfigureAwait(false))
        {
            _ = Project.Call(Sample.SourceText);
            bool IsDisconnected = Sample.WaitFor(() => Compiler.IsDisconnected);
            CodeBase Sent = Serializer.DeserializeCodeBase(Compiler.Request.Data);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(IsDisconnected, Is.True);
            Assert.That(Compiler.Request.IsSupported, Is.True);
            Assert.That(Compiler.Request.CompilationId, Is.EqualTo(CompilationIdProvider.GetCompilationId(Sample.ProjectPath, Sample.IntermediateOutputPath, AnalyzerSession.ClientName)));
            Assert.That(Sent.TriggerFilePath, Is.EqualTo(Sample.TriggerPath));
            Assert.That(Sent.Projects.Single().SourceFiles.Single().Text, Is.EqualTo(Sample.SourceText));
            Assert.That(Project.Host.StartList.Select(p => p.CompilerPath), Is.EqualTo([Sample.CompilerPath]));
        }
    }

    [Test]
    public async Task TestCompilerAlreadyRunning()
    {
        TestSession Project = new(new TestCompilerHost { IsRunning = true });

        bool IsVerified = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult()).ConfigureAwait(false);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsVerified, Is.True);
        Assert.That(Project.Host.StartList, Is.Empty);
    }

    // A call with the same text, such as the one caused by the trigger file, is not activity.
    [Test]
    public async Task TestNoActivity()
    {
        TestSession Project = new();

        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult()).ConfigureAwait(false);
        _ = Project.Call(Sample.SourceText);
        SessionState StateAfterCall = Project.Session.State;
        _ = Project.Call(EditedText);
        SessionState StateAfterEdit = Project.Session.State;

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(StateAfterCall, Is.EqualTo(SessionState.Idle));
        Assert.That(StateAfterEdit, Is.Not.EqualTo(SessionState.Idle));
    }

    // The same text with another encoding, such as a file read from disk then opened in the editor, is not activity.
    [Test]
    public async Task TestEncodingIsNotActivity()
    {
        TestSession Project = new();
        SyntaxTree Tree = CSharpSyntaxTree.ParseText(SourceText.From(Sample.SourceText, Encoding.Unicode), path: Sample.SourcePath);

        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult()).ConfigureAwait(false);
        _ = Project.Call(Sample.CreateCompilation(Tree), Tree);

        Assert.That(Project.Session.State, Is.EqualTo(SessionState.Idle));
    }

    // Each call restarts the inactivity timeout.
    [Test]
    public void TestInactivityTimeoutRestarts()
    {
        TestSession Project = new(new TestCompilerHost { InactivityTimeout = TimeSpan.FromSeconds(2) });
        bool IsAlwaysActive = true;

        for (int i = 0; i < 12; i++)
        {
            _ = Project.Call($"{Sample.SourceText}// Comment {i}.\n");
            Thread.Sleep(250);
            IsAlwaysActive &= Project.Session.State == SessionState.Active;
        }

        Assert.That(IsAlwaysActive, Is.True);
    }

    [Test]
    public void TestNoPipe()
    {
        TestSession Project = new(new TestCompilerHost { PipeTimeout = TimeSpan.FromMilliseconds(200) });

        _ = Project.Call(Sample.SourceText);
        bool IsLooking = Project.WaitForState(SessionState.LookingForPipe);
        bool IsIdle = Project.WaitForState(SessionState.Idle);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsLooking, Is.True);
        Assert.That(IsIdle, Is.True);
        Assert.That(Project.Host.StartList, Has.Count.EqualTo(1));
    }

    [Test]
    public void TestWorkerThread()
    {
        TestSession Project = new(new TestCompilerHost { PipeTimeout = TimeSpan.Zero });

        _ = Project.Call(Sample.SourceText);
        bool IsIdle = Project.WaitForState(SessionState.Idle);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsIdle, Is.True);
        Assert.That(Project.Host.WorkerThread?.IsBackground, Is.True);
        Assert.That(Project.Host.WorkerThread?.Name, Is.EqualTo("CAWD analyzer"));
    }

    // All the pipes are tried, with a delay before they are tried again.
    [Test]
    public void TestPipeSearch()
    {
        const int PipeCount = 3;
        const int MaxSearchCount = 5;

        TestSession Project = new(new TestCompilerHost { PipeTimeout = TimeSpan.FromMilliseconds(400), RetryDelay = TimeSpan.FromMilliseconds(200) });
        SyntaxTree Tree = Sample.ParseTree(Sample.SourceText);
        Dictionary<string, string> Table = TestOptions.CreateTable();
        Table["build_property.csharpv_compiler_pipe_count"] = "3";

        _ = CawdAnalyzer.OpenCawdAnalyzer(Sample.CreateCompilation(Tree), TestOptions.Create(Table, Sample.TriggerPath), Project.Session);
        bool IsIdle = Project.WaitForState(SessionState.Idle);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsIdle, Is.True);
        Assert.That(Project.Host.PipeIndexList.Distinct(), Is.EqualTo([0, 1, 2]));
        Assert.That(Project.Host.PipeIndexList, Has.Count.InRange(PipeCount * 2, PipeCount * MaxSearchCount));
    }

    // Without a separator, the two compilations would have the same fingerprint.
    [Test]
    public async Task TestFingerprintSeparator()
    {
        TestSession Project = new(new TestCompilerHost { InactivityTimeout = TimeSpan.FromMilliseconds(500) });
        SyntaxTree First = Sample.ParseTree(Sample.SourceText);
        SyntaxTree Second = Sample.ParseTree(Sample.OtherSourceText, Sample.OtherSourcePath);
        SyntaxTree Combined = Sample.ParseTree(Sample.OtherSourceText, $"{Sample.SourcePath}|{Sample.GetHash(First)}{Sample.OtherSourcePath}");
        FakeCompiler Compiler = Project.StartCompiler(FakeCompiler.Answer(Sample.CreateResult()));

        await using (Compiler.ConfigureAwait(false))
        {
            _ = Project.Call(Sample.CreateCompilation(First, Second), First);
            bool IsIdle = Sample.WaitFor(() => Compiler.IsDisconnected) && Project.WaitForState(SessionState.Idle);
            _ = Project.Call(Sample.CreateCompilation(Combined), Combined);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(IsIdle, Is.True);
            Assert.That(Project.Session.State, Is.EqualTo(SessionState.Active));
        }
    }

    // The request doesn't fit in the buffer of the pipe, and is sent in several blocks.
    [Test]
    public async Task TestLargeRequest()
    {
        TestSession Project = new();
        FakeCompiler Compiler = Project.StartCompiler(FakeCompiler.Answer(Sample.CreateResult()));

        await using (Compiler.ConfigureAwait(false))
        {
            _ = Project.Call(LargeText);
            bool IsVerified = Sample.WaitFor(() => Compiler.IsDisconnected) && Project.WaitForState(SessionState.Idle);
            CodeBase Sent = Serializer.DeserializeCodeBase(Compiler.Request.Data);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(Sample.GetFrameLength(LargeText), Is.GreaterThan(Constants.PipeSize * 3));
            Assert.That(IsVerified, Is.True);
            Assert.That(Sent.Projects.Single().SourceFiles.Single().Text, Is.EqualTo(LargeText));
        }
    }

    // The frame of the request has the maximum size.
    [Test]
    public async Task TestRequestAtMaximumSize()
    {
        TestSession Project = new(new TestCompilerHost { MaxFrameSize = Sample.GetFrameLength(Sample.SourceText) });

        bool IsVerified = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult()).ConfigureAwait(false);

        Assert.That(IsVerified, Is.True);
    }

    [Test]
    public void TestRequestTooLarge()
    {
        TestSession Project = new(new TestCompilerHost { MaxFrameSize = Sample.GetFrameLength(Sample.SourceText) - 1 });

        _ = Project.Call(Sample.SourceText);
        bool IsIdle = Project.WaitForState(SessionState.Idle);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsIdle, Is.True);
        Assert.That(Project.Host.StartList, Is.Empty);
    }

    [TestCase(0)]
    [TestCase(2)]
    [TestCase(4)]
    [TestCase(99)]
    public async Task TestStopInWaitingForReceived(int code)
        => await CheckStateAsync((pipe, _) => FakeCompiler.WriteCodeAsync(pipe, code), SessionState.Stop).ConfigureAwait(false);

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(99)]
    public async Task TestStopInWaitingForVerification(int code)
        => await CheckStateAsync(async (pipe, _) =>
        {
            await FakeCompiler.WriteNotificationAsync(pipe, Notification.Received).ConfigureAwait(false);
            await FakeCompiler.WriteCodeAsync(pipe, code).ConfigureAwait(false);
        }, SessionState.Stop).ConfigureAwait(false);

    // A compiler of version 1.0 closes the pipe when a request is larger than the buffer of the pipe.
    [Test]
    public async Task TestClosedInSendingRequest()
        => await CheckStateAsync(new TestSession(), (pipe, _) => pipe.DisposeAsync().AsTask(), SessionState.Idle, LargeText, isDataRead: false).ConfigureAwait(false);

    [Test]
    public async Task TestClosedInWaitingForReceived()
        => await CheckStateAsync((pipe, _) => pipe.DisposeAsync().AsTask(), SessionState.Idle).ConfigureAwait(false);

    [Test]
    public async Task TestClosedInWaitingForVerification()
        => await CheckStateAsync(async (pipe, _) =>
        {
            await FakeCompiler.WriteNotificationAsync(pipe, Notification.Received).ConfigureAwait(false);
            await pipe.DisposeAsync().ConfigureAwait(false);
        }, SessionState.Idle).ConfigureAwait(false);

    [Test]
    public async Task TestBusyTimeout()
    {
        TestSession Project = new(new TestCompilerHost { BusyTimeout = TimeSpan.FromMilliseconds(300) });

        await CheckStateAsync(Project, (pipe, _) => FakeCompiler.WriteNotificationAsync(pipe, Notification.Received), SessionState.Idle).ConfigureAwait(false);
    }

    // Each Busy notification restarts the timeout, and the first notification can be Busy.
    [Test]
    public async Task TestBusy()
    {
        TestSession Project = new(new TestCompilerHost { BusyTimeout = TimeSpan.FromSeconds(1) });
        bool IsWaiting = true;

        await CheckStateAsync(Project, async (pipe, request) =>
        {
            for (int i = 0; i < 8; i++)
            {
                await FakeCompiler.WriteNotificationAsync(pipe, Notification.Busy).ConfigureAwait(false);
                await Task.Delay(250).ConfigureAwait(false);
                IsWaiting &= Project.Session.State == SessionState.WaitingForVerification;
            }

            await FakeCompiler.WriteNotificationAsync(pipe, Notification.Ready).ConfigureAwait(false);
            await FakeCompiler.WriteAsync(pipe, FakeCompiler.GetResultBytes(Sample.CreateResult(), request)).ConfigureAwait(false);
        }, SessionState.Idle).ConfigureAwait(false);

        Assert.That(IsWaiting, Is.True);
    }

    // Without activity there is no timeout: the request is canceled only once the user is active.
    [Test]
    public async Task TestCancellation()
    {
        TestSession Project = new(new TestCompilerHost { InactivityTimeout = TimeSpan.FromSeconds(1) });
        FakeCompiler Compiler = Project.StartCompiler((_, _) => Task.CompletedTask);

        await using (Compiler.ConfigureAwait(false))
        {
            _ = Project.Call(Sample.SourceText);
            _ = Project.WaitForState(SessionState.WaitingForReceived);
            Thread.Sleep(Project.Host.CancellationTimeout * 2);
            SessionState StateWithoutActivity = Project.Session.State;

            _ = Project.Call(EditedText);
            bool IsDisconnected = Sample.WaitFor(() => Compiler.IsDisconnected);
            bool IsActive = Project.WaitForState(SessionState.Active);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(StateWithoutActivity, Is.EqualTo(SessionState.WaitingForReceived));
            Assert.That(IsDisconnected, Is.True);
            Assert.That(IsActive, Is.True);
        }
    }

    // The compiler doesn't read the request: without activity there is no timeout, and the request is canceled only once the user is active.
    [Test]
    public async Task TestCancellationInSendingRequest()
    {
        TestSession Project = new(new TestCompilerHost { InactivityTimeout = TimeSpan.FromSeconds(1) });
        TaskCompletionSource Canceled = new();

        // The compiler waits for the disconnection only once the request is canceled, since waiting reads the rest of the request.
        FakeCompiler Compiler = Project.StartCompiler((_, _) => Canceled.Task, isDataRead: false);

        await using (Compiler.ConfigureAwait(false))
        {
            _ = Project.Call(LargeText);
            _ = Project.WaitForState(SessionState.SendingRequest);
            Thread.Sleep(Project.Host.CancellationTimeout * 2);
            SessionState StateWithoutActivity = Project.Session.State;

            _ = Project.Call(EditedText);
            bool IsActive = Project.WaitForState(SessionState.Active);
            Canceled.SetResult();
            bool IsDisconnected = Sample.WaitFor(() => Compiler.IsDisconnected);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(StateWithoutActivity, Is.EqualTo(SessionState.SendingRequest));
            Assert.That(IsActive, Is.True);
            Assert.That(IsDisconnected, Is.True);
        }
    }

    // The code edited during a verification is verified again once the user is inactive.
    [Test]
    public async Task TestActivityDuringVerification()
    {
        TestSession Project = new();
        TaskCompletionSource Edited = new();

        FakeCompiler Compiler = Project.StartCompiler(async (pipe, request) =>
        {
            await FakeCompiler.WriteNotificationAsync(pipe, Notification.Received).ConfigureAwait(false);
            await Edited.Task.ConfigureAwait(false);
            await FakeCompiler.WriteNotificationAsync(pipe, Notification.Ready).ConfigureAwait(false);
            await FakeCompiler.WriteAsync(pipe, FakeCompiler.GetResultBytes(Sample.CreateResult(), request)).ConfigureAwait(false);
        });

        await using (Compiler.ConfigureAwait(false))
        {
            _ = Project.Call(Sample.SourceText);
            _ = Project.WaitForState(SessionState.WaitingForVerification);
            _ = Project.Call(EditedText);
            Edited.SetResult();
            _ = Sample.WaitFor(() => Compiler.IsDisconnected);
        }

        FakeCompiler NextCompiler = Project.StartCompiler(FakeCompiler.Answer(Sample.CreateResult()));

        await using (NextCompiler.ConfigureAwait(false))
        {
            bool IsVerified = Sample.WaitFor(() => NextCompiler.IsDisconnected) && Project.WaitForState(SessionState.Idle);
            CodeBase Sent = Serializer.DeserializeCodeBase(NextCompiler.Request.Data);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(IsVerified, Is.True);
            Assert.That(Sent.Projects.Single().SourceFiles.Single().Text, Is.EqualTo(EditedText));
        }
    }

    // The inactivity timeout restarts when the verification ends, even if the last activity is older.
    [Test]
    public async Task TestTimeoutRestartsAfterVerification()
    {
        TestSession Project = new(new TestCompilerHost { InactivityTimeout = TimeSpan.FromSeconds(1), CancellationTimeout = Sample.WaitTimeout });
        TaskCompletionSource Edited = new();

        FakeCompiler Compiler = Project.StartCompiler(async (pipe, request) =>
        {
            await Edited.Task.ConfigureAwait(false);
            await Task.Delay(1500).ConfigureAwait(false);
            await FakeCompiler.Answer(Sample.CreateResult())(pipe, request).ConfigureAwait(false);
        });

        await using (Compiler.ConfigureAwait(false))
        {
            _ = Project.Call(Sample.SourceText);
            bool IsWaiting = Project.WaitForState(SessionState.WaitingForReceived);
            _ = Project.Call(EditedText);
            Edited.SetResult();
            bool IsDisconnected = Sample.WaitFor(() => Compiler.IsDisconnected);
            await Task.Delay(300).ConfigureAwait(false);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(IsWaiting, Is.True);
            Assert.That(IsDisconnected, Is.True);
            Assert.That(Project.Session.State, Is.EqualTo(SessionState.Active));
        }
    }

    [Test]
    public void TestUnexpectedException()
    {
        TestSession Project = new(new TestCompilerHost { IsFailing = true });

        _ = Project.Call(Sample.SourceText);

        Assert.That(Project.WaitForState(SessionState.Stop), Is.True);
    }

    [Test]
    public async Task TestStopRemovesErrors()
    {
        TestSession Project = new();
        VerificationResult Result = Sample.CreateResult(Sample.CreateDiagnostic(Sample.CreateSpan(Sample.SourceText, "Second")));

        _ = await Project.VerifyAsync(Sample.SourceText, Result).ConfigureAwait(false);
        SyntaxTree Tree = Sample.ParseTree(Sample.SourceText);
        CSharpCompilation Compilation = Sample.CreateCompilation(Tree);
        CawdCompilation OpenedBeforeStop = CawdAnalyzer.OpenCawdAnalyzer(Compilation, TestOptions.CreateDefault(), Project.Session);
        int CountBeforeStop = OpenedBeforeStop.GetVerificationResults(Tree).Length;
        await CheckStateAsync(Project, (pipe, _) => FakeCompiler.WriteNotificationAsync(pipe, Notification.Rejected), SessionState.Stop, EditedText).ConfigureAwait(false);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(CountBeforeStop, Is.EqualTo(1));
        Assert.That(OpenedBeforeStop.GetVerificationResults(Tree), Is.Empty);
        Assert.That(Project.Session.TryRecordCall(new ProjectInput(Sample.Key, CompilerSettings.Empty, Sample.TriggerPath, Compilation)), Is.False);
        Assert.That(Project.Call(EditedText), Is.Empty);
        Assert.That(Project.Call(Sample.SourceText), Is.Empty);
        Assert.That(Project.Session.State, Is.EqualTo(SessionState.Stop));
    }

    private static async Task CheckStateAsync(Func<Stream, BufferBlock, Task> script, SessionState expected)
        => await CheckStateAsync(new TestSession(), script, expected).ConfigureAwait(false);

    // Checks the state after the pipe is closed on either side.
    private static async Task CheckStateAsync(TestSession project, Func<Stream, BufferBlock, Task> script, SessionState expected, string text = Sample.SourceText, bool isDataRead = true)
    {
        FakeCompiler Compiler = project.StartCompiler(script, isDataRead);

        await using (Compiler.ConfigureAwait(false))
        {
            _ = project.Call(text);
            bool IsDisconnected = Sample.WaitFor(() => Compiler.IsDisconnected);
            bool IsExpected = project.WaitForState(expected);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(IsDisconnected, Is.True);
            Assert.That(IsExpected, Is.True);
        }
    }
}
