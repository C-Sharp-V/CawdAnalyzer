namespace CSharpV.Cawd.Analyzer.Test;

using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CSharpV.Cawd.Interface;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

[TestFixture]
internal sealed class ResultTests
{
    private const string Word = "Second";
    private const string OtherWord = "First";

    [Test]
    public async Task TestErrors()
    {
        TestSession Project = new();
        VerificationDiagnostic Diagnostic = CreateDiagnostic(Word) with
        {
            RelatedLocations = [new RelatedLocation { Message = "Related.", Location = Sample.CreateSpan(Sample.SourceText, OtherWord) }],
        };

        bool IsVerified = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(Diagnostic)).ConfigureAwait(false);
        ImmutableArray<VerificationError> Errors = Project.Call(Sample.SourceText);

        Assert.That(Errors, Has.Length.EqualTo(1));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsVerified, Is.True);
        Assert.That(Errors[0].Id, Is.EqualTo(Sample.ErrorId));
        Assert.That(Errors[0].Severity, Is.EqualTo(DiagnosticSeverity.Error));
        Assert.That(Errors[0].Message, Is.EqualTo($"{Sample.ErrorMessage} Related: Related."));
        Assert.That(Sample.GetText(Errors[0].Location), Is.EqualTo(Word));
        Assert.That(Errors[0].AdditionalLocations.Select(Sample.GetText), Is.EqualTo([OtherWord]));
    }

    [Test]
    public async Task TestRelatedLocationChanged()
    {
        TestSession Project = new();
        VerificationDiagnostic Diagnostic = CreateDiagnostic(Word) with
        {
            RelatedLocations = [new RelatedLocation { Location = Sample.CreateSpan(Sample.SourceText, OtherWord) }],
        };

        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(Diagnostic)).ConfigureAwait(false);
        ImmutableArray<VerificationError> Errors = Project.Call(Sample.SourceText.Replace(OtherWord, "Renamed", StringComparison.Ordinal));

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Sample.GetTexts(Errors), Is.EqualTo([Word]));
        Assert.That(Errors.SelectMany(p => p.AdditionalLocations), Is.Empty);
    }

    [Test]
    public async Task TestErrorOfAnotherFile()
    {
        TestSession Project = new();
        SyntaxTree Tree = Sample.ParseTree(Sample.SourceText);
        SyntaxTree OtherTree = Sample.ParseTree(Sample.OtherSourceText, Sample.OtherSourcePath);

        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(CreateDiagnostic(Word))).ConfigureAwait(false);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Project.Call(Sample.CreateCompilation(Tree, OtherTree), OtherTree), Is.Empty);
        Assert.That(Project.Call(Sample.CreateCompilation(OtherTree), Tree), Is.Empty);
    }

    // The path and the text are those of the syntax tree of the error.
    [Test]
    public async Task TestTreeOfAnotherCompilation()
    {
        TestSession Project = new();
        CSharpCompilation Compilation = Sample.CreateCompilation(Sample.ParseTree(Sample.SourceText));

        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(CreateDiagnostic(Word))).ConfigureAwait(false);

        Assert.That(Project.Call(Compilation, Sample.ParseTree(Sample.SourceText)), Is.Empty);
    }

    // The error is removed when the text changes: it is not reported again if the user undoes the change.
    [Test]
    public async Task TestUndo()
    {
        TestSession Project = new();

        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(CreateDiagnostic(OtherWord), CreateDiagnostic(Word))).ConfigureAwait(false);
        ImmutableArray<VerificationError> EditedErrors = Project.Call(Sample.SourceText.Replace(Word, "Renamed", StringComparison.Ordinal));
        ImmutableArray<VerificationError> Errors = Project.Call(Sample.SourceText);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Sample.GetTexts(EditedErrors), Is.EqualTo([OtherWord]));
        Assert.That(Sample.GetTexts(Errors), Is.EqualTo([OtherWord]));
    }

    [Test]
    public async Task TestPreviousErrorsReplaced()
    {
        const string EditedText = $"{Sample.SourceText}// Comment.\n";

        TestSession Project = new();

        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(CreateDiagnostic(Word))).ConfigureAwait(false);
        bool IsVerified = await Project.VerifyAsync(EditedText, VerificationResult.Empty with { Status = VerificationStatus.Verified }).ConfigureAwait(false);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsVerified, Is.True);
        Assert.That(Project.Call(EditedText), Is.Empty);
    }

    [Test]
    public async Task TestErrorsOfAnotherProjectKept()
    {
        TestSession Project = new();

        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(CreateDiagnostic(Word))).ConfigureAwait(false);
        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(CreateDiagnostic(OtherWord)), Sample.OtherProjectPath).ConfigureAwait(false);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Sample.GetTexts(Project.Call(Sample.SourceText)), Is.EqualTo([Word]));
        Assert.That(Sample.GetTexts(Project.Call(Sample.SourceText, Sample.OtherProjectPath)), Is.EqualTo([OtherWord]));
    }

    // The unsupported features replace the errors of the verified project.
    [Test]
    public async Task TestUnsupported()
    {
        const string EditedText = $"{Sample.SourceText}// Comment.\n";

        TestSession Project = new();

        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(CreateDiagnostic(Word)), Sample.OtherProjectPath).ConfigureAwait(false);
        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(CreateDiagnostic(Word))).ConfigureAwait(false);
        bool IsVerified = await Project.VerifyAsync(EditedText, Sample.CreateResult(CreateDiagnostic(OtherWord)) with { Status = VerificationStatus.Unsupported }).ConfigureAwait(false);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsVerified, Is.True);
        Assert.That(Sample.GetTexts(Project.Call(EditedText)), Is.EqualTo([OtherWord]));
        Assert.That(Sample.GetTexts(Project.Call(Sample.SourceText, Sample.OtherProjectPath)), Is.EqualTo([Word]));
    }

    // The errors of the verified project are removed, even if the result doesn't list the unsupported features.
    [Test]
    public async Task TestUnsupportedNotListed()
    {
        const string EditedText = $"{Sample.SourceText}// Comment.\n";

        TestSession Project = new();

        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(CreateDiagnostic(Word))).ConfigureAwait(false);
        bool IsVerified = await Project.VerifyAsync(EditedText, VerificationResult.Empty with { Status = VerificationStatus.Unsupported }).ConfigureAwait(false);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsVerified, Is.True);
        Assert.That(Project.Call(EditedText), Is.Empty);
    }

    // The errors of the project are removed, and are not reported again if the user undoes the change.
    [Test]
    public async Task TestTooLarge()
    {
        const string LargeText = $"{Sample.SourceText}// Comment.\n";

        TestSession Project = new(new TestCompilerHost { MaxFrameSize = Sample.GetFrameLength(Sample.SourceText) });

        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(CreateDiagnostic(Word)), Sample.OtherProjectPath).ConfigureAwait(false);
        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(CreateDiagnostic(Word))).ConfigureAwait(false);
        _ = Project.Call(LargeText);
        bool IsIdle = Project.WaitForState(SessionState.Idle);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsIdle, Is.True);
        Assert.That(Project.Call(LargeText), Is.Empty);
        Assert.That(Project.Call(Sample.SourceText), Is.Empty);
        Assert.That(Sample.GetTexts(Project.Call(Sample.SourceText, Sample.OtherProjectPath)), Is.EqualTo([Word]));
    }

    [TestCase(VerificationStatus.Failed)]
    [TestCase(VerificationStatus.InvalidCodeBase)]
    [TestCase((VerificationStatus)99)]
    public async Task TestDiscardedStatus(VerificationStatus status)
        => await CheckDiscardedAsync(FakeCompiler.Answer(Sample.CreateResult(CreateDiagnostic(OtherWord)) with { Status = status })).ConfigureAwait(false);

    [Test]
    public async Task TestWrongCompilationId()
        => await CheckDiscardedAsync(FakeCompiler.AnswerBytes(p => FakeCompiler.GetResultBytes(Sample.CreateResult(CreateDiagnostic(OtherWord)), p with { CompilationId = p.CompilationId + 1 }))).ConfigureAwait(false);

    [Test]
    public async Task TestInvalidLength()
        => await CheckDiscardedAsync(FakeCompiler.AnswerBytes(_ => BitConverter.GetBytes(-1))).ConfigureAwait(false);

    [Test]
    public async Task TestInvalidContent()
        => await CheckDiscardedAsync(FakeCompiler.AnswerBytes(_ => [.. BitConverter.GetBytes(4), 0xFF, 0xFF, 0xFF, 0xFF])).ConfigureAwait(false);

    [Test]
    public async Task TestClosedInHeader()
        => await CheckDiscardedAsync(FakeCompiler.AnswerBytes(_ => [0, 0])).ConfigureAwait(false);

    [Test]
    public async Task TestClosedInContent()
        => await CheckDiscardedAsync(FakeCompiler.AnswerBytes(_ => [.. BitConverter.GetBytes(100), 0])).ConfigureAwait(false);

    // The missing bytes are zeros, as in the complete result: the frame must not be completed with the zeros of the buffer.
    [Test]
    public async Task TestClosedBeforeTrailingZeros()
        => await CheckDiscardedAsync(FakeCompiler.AnswerBytes(p => WithoutTrailingZeros(FakeCompiler.GetResultBytes(Sample.CreateResult(CreateDiagnostic(OtherWord)), p)))).ConfigureAwait(false);

    // The compiler stops sending the result before its length is complete, without closing the pipe.
    [Test]
    public async Task TestTransferTimeoutInHeader()
        => await CheckDiscardedAsync(CreateTransferTimeoutSession(), AnswerPart([0, 0])).ConfigureAwait(false);

    // The compiler stops sending the result before its content is complete, without closing the pipe.
    [Test]
    public async Task TestTransferTimeoutInContent()
        => await CheckDiscardedAsync(CreateTransferTimeoutSession(), AnswerPart([.. BitConverter.GetBytes(100), 0])).ConfigureAwait(false);

    // The result doesn't fit in the buffer of the pipe, and is received in several parts.
    [Test]
    public async Task TestLargeResult()
    {
        TestSession Project = new();
        string LongMessage = new('x', Constants.PipeSize * 3);
        VerificationDiagnostic Diagnostic = CreateDiagnostic(Word) with { Message = LongMessage };
        VerificationResult Result = Sample.CreateResult(Diagnostic);

        bool IsVerified = await Project.VerifyAsync(Sample.SourceText, Result).ConfigureAwait(false);
        ImmutableArray<VerificationError> Errors = Project.Call(Sample.SourceText);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(DataExchange.GetVerificationResultBytes(Result, truncate: false), Has.Length.GreaterThan(Constants.PipeSize * 3));
        Assert.That(IsVerified, Is.True);
        Assert.That(Errors.Select(p => p.Message), Is.EqualTo([LongMessage]));
    }

    // The compiler is not required to send the result in a single write, and the timeout restarts at each part.
    [Test]
    public async Task TestLateResult()
    {
        TestSession Project = new(new TestCompilerHost { BusyTimeout = TimeSpan.FromMilliseconds(200), TransferTimeout = TimeSpan.FromSeconds(1) });

        FakeCompiler Compiler = Project.StartCompiler(async (pipe, request) =>
        {
            byte[] ResultBytes = FakeCompiler.GetResultBytes(Sample.CreateResult(CreateDiagnostic(Word)), request);

            await FakeCompiler.WriteNotificationAsync(pipe, Notification.Received).ConfigureAwait(false);
            await FakeCompiler.WriteNotificationAsync(pipe, Notification.Ready).ConfigureAwait(false);
            await Task.Delay(400).ConfigureAwait(false);
            await FakeCompiler.WriteAsync(pipe, ResultBytes[..2]).ConfigureAwait(false);
            await Task.Delay(400).ConfigureAwait(false);
            await FakeCompiler.WriteAsync(pipe, ResultBytes[2..10]).ConfigureAwait(false);
            await Task.Delay(400).ConfigureAwait(false);
            await FakeCompiler.WriteAsync(pipe, ResultBytes[10..]).ConfigureAwait(false);
        });

        await using (Compiler.ConfigureAwait(false))
        {
            _ = Project.Call(Sample.SourceText);
            bool IsReading = Project.WaitForState(SessionState.ReceivingResult);
            bool IsIdle = Project.WaitForState(SessionState.Idle);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(IsReading, Is.True);
            Assert.That(IsIdle, Is.True);
            Assert.That(Sample.GetTexts(Project.Call(Sample.SourceText)), Is.EqualTo([Word]));
        }
    }

    [Test]
    public void TestUnknownProject()
    {
        TestSession Project = new();
        SyntaxTree Tree = Sample.ParseTree(Sample.SourceText);

        ImmutableArray<VerificationError> Errors = Project.Session.GetErrors(Sample.Key, Sample.CreateCompilation(Tree), Tree);

        Assert.That(Errors, Is.Empty);
    }

    // In this state, as while waiting for the verification, an error in changed text is removed: it is not reported again if the user undoes the change.
    [Test]
    public async Task TestUndoInReceivingResult()
    {
        const string NextText = $"{Sample.SourceText}// Comment.\n";

        TestSession Project = new();
        TaskCompletionSource Edited = new();

        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(CreateDiagnostic(Word))).ConfigureAwait(false);

        FakeCompiler Compiler = Project.StartCompiler(async (pipe, _) =>
        {
            await FakeCompiler.WriteNotificationAsync(pipe, Notification.Received).ConfigureAwait(false);
            await FakeCompiler.WriteNotificationAsync(pipe, Notification.Ready).ConfigureAwait(false);
            await Edited.Task.ConfigureAwait(false);
            await pipe.DisposeAsync().ConfigureAwait(false);
        });

        await using (Compiler.ConfigureAwait(false))
        {
            _ = Project.Call(NextText);
            bool IsReading = Project.WaitForState(SessionState.ReceivingResult);
            ImmutableArray<VerificationError> EditedErrors = Project.Call(NextText.Replace(Word, "Renamed", StringComparison.Ordinal));
            ImmutableArray<VerificationError> Errors = Project.Call(NextText);
            Edited.SetResult();

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(IsReading, Is.True);
            Assert.That(EditedErrors, Is.Empty);
            Assert.That(Errors, Is.Empty);
        }
    }

    // In the Inactive state, an error in changed text is kept: it is reported again if the user undoes the change.
    [Test]
    public async Task TestUndoInInactive()
    {
        const string NextText = $"{Sample.SourceText}// Comment.\n";

        TestSession Project = new();
        TaskCompletionSource<ImmutableArray<VerificationError>> Edited = new();
        SessionState CheckedState = SessionState.Idle;

        _ = await Project.VerifyAsync(Sample.SourceText, Sample.CreateResult(CreateDiagnostic(Word))).ConfigureAwait(false);

        Project.Host.OnNextCompilerCheck(() =>
        {
            CheckedState = Project.Session.State;
            Edited.SetResult(Project.Call(NextText.Replace(Word, "Renamed", StringComparison.Ordinal)));
        });

        _ = Project.Call(NextText);
        ImmutableArray<VerificationError> EditedErrors = await Edited.Task.WaitAsync(Sample.WaitTimeout).ConfigureAwait(false);
        ImmutableArray<VerificationError> Errors = Project.Call(NextText);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(CheckedState, Is.EqualTo(SessionState.Inactive));
        Assert.That(EditedErrors, Is.Empty);
        Assert.That(Sample.GetTexts(Errors), Is.EqualTo([Word]));
    }

    // The text changes after the request is sent: an error in the changed text is not reported.
    [Test]
    public async Task TestTextChangedDuringVerification()
    {
        TestSession Project = new(new TestCompilerHost { InactivityTimeout = TimeSpan.FromMilliseconds(500) });
        string EditedText = Sample.SourceText.Replace(Word, "Renamed", StringComparison.Ordinal);
        TaskCompletionSource Edited = new();

        FakeCompiler Compiler = Project.StartCompiler(async (pipe, request) =>
        {
            await Edited.Task.ConfigureAwait(false);
            await FakeCompiler.Answer(Sample.CreateResult(CreateDiagnostic(OtherWord), CreateDiagnostic(Word)))(pipe, request).ConfigureAwait(false);
        });

        await using (Compiler.ConfigureAwait(false))
        {
            _ = Project.Call(Sample.SourceText);
            bool IsSent = Sample.WaitFor(() => Compiler.IsRequestRead);
            _ = Project.Call(EditedText);
            Edited.SetResult();
            bool IsDisconnected = Sample.WaitFor(() => Compiler.IsDisconnected);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(IsSent, Is.True);
            Assert.That(IsDisconnected, Is.True);
            Assert.That(Sample.GetTexts(Project.Call(EditedText)), Is.EqualTo([OtherWord]));

            // The error was not stored: it is not reported if the user undoes the change.
            Assert.That(Sample.GetTexts(Project.Call(Sample.SourceText)), Is.EqualTo([OtherWord]));
        }
    }

    // The result of a project is discarded if another project has become the last one for which there was activity.
    [Test]
    public async Task TestProjectChangedDuringVerification()
    {
        TestSession Project = new(new TestCompilerHost { InactivityTimeout = TimeSpan.FromMilliseconds(500) });
        TaskCompletionSource Edited = new();

        FakeCompiler Compiler = Project.StartCompiler(async (pipe, request) =>
        {
            await Edited.Task.ConfigureAwait(false);
            await FakeCompiler.Answer(Sample.CreateResult(CreateDiagnostic(Word)))(pipe, request).ConfigureAwait(false);
        });

        await using (Compiler.ConfigureAwait(false))
        {
            _ = Project.Call(Sample.SourceText);
            _ = Sample.WaitFor(() => Compiler.IsRequestRead);
            _ = Project.Call(Sample.SourceText, Sample.OtherProjectPath);
            Edited.SetResult();
            bool IsDisconnected = Sample.WaitFor(() => Compiler.IsDisconnected);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(IsDisconnected, Is.True);
            Assert.That(Project.Call(Sample.SourceText), Is.Empty);
        }
    }

    private static VerificationDiagnostic CreateDiagnostic(string word)
        => Sample.CreateDiagnostic(Sample.CreateSpan(Sample.SourceText, word));

    private static byte[] WithoutTrailingZeros(byte[] bytes)
        => bytes.AsSpan().TrimEnd((byte)0).ToArray();

    private static TestSession CreateTransferTimeoutSession()
        => new(new TestCompilerHost { TransferTimeout = TimeSpan.FromMilliseconds(300) });

    // Writes Received and Ready, then the first bytes of the result, and doesn't close the pipe.
    private static Func<Stream, BufferBlock, Task> AnswerPart(byte[] bytes)
        => async (pipe, _) =>
        {
            await FakeCompiler.WriteNotificationAsync(pipe, Notification.Received).ConfigureAwait(false);
            await FakeCompiler.WriteAsync(pipe, [.. DataExchange.GetNotificationBytes(Notification.Ready), .. bytes]).ConfigureAwait(false);
        };

    private static async Task CheckDiscardedAsync(Func<Stream, BufferBlock, Task> script)
        => await CheckDiscardedAsync(new TestSession(), script).ConfigureAwait(false);

    // Checks that a second verification ends in the Idle state, and that the errors of the first one are kept.
    private static async Task CheckDiscardedAsync(TestSession project, Func<Stream, BufferBlock, Task> script)
    {
        const string EditedText = $"{Sample.SourceText}// Comment.\n";

        _ = await project.VerifyAsync(Sample.SourceText, Sample.CreateResult(CreateDiagnostic(Word))).ConfigureAwait(false);
        FakeCompiler Compiler = project.StartCompiler(script);

        await using (Compiler.ConfigureAwait(false))
        {
            _ = project.Call(EditedText);
            bool IsDisconnected = Sample.WaitFor(() => Compiler.IsDisconnected);
            bool IsIdle = project.WaitForState(SessionState.Idle);

            using IDisposable Scope = Assert.EnterMultipleScope();
            Assert.That(IsDisconnected, Is.True);
            Assert.That(IsIdle, Is.True);
            Assert.That(Sample.GetTexts(project.Call(EditedText)), Is.EqualTo([Word]));
        }
    }
}
