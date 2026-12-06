namespace CSharpV.Cawd.Analyzer.Test;

using System;
using System.Collections.Immutable;
using CSharpV.Cawd.Interface;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using NUnit.Framework;

[TestFixture]
internal sealed class ApiTests
{
    [Test]
    public void TestNullArguments()
    {
        CSharpCompilation Compilation = Sample.CreateCompilation();
        AnalyzerOptions Options = TestOptions.Create([]);
        Compilation NullCompilation = Sample.CreateNull<Compilation>();
        AnalyzerOptions NullOptions = Sample.CreateNull<AnalyzerOptions>();
        SyntaxTree NullTree = Sample.CreateNull<SyntaxTree>();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(() => CawdAnalyzer.OpenCawdAnalyzer(NullCompilation, Options), Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("compilation"));
        Assert.That(() => CawdAnalyzer.OpenCawdAnalyzer(Compilation, NullOptions), Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("options"));
        Assert.That(() => CawdAnalyzer.OpenCawdAnalyzer(Compilation, Options).GetVerificationResults(NullTree), Throws.ArgumentNullException.With.Property(nameof(ArgumentException.ParamName)).EqualTo("syntaxTree"));
    }

    [Test]
    public void TestNotVerified()
    {
        SyntaxTree Tree = Sample.ParseTree(Sample.SourceText);

        CawdCompilation Result = CawdAnalyzer.OpenCawdAnalyzer(Sample.CreateCompilation(Tree), TestOptions.Create([]));

        Assert.That(Result.GetVerificationResults(Tree), Is.Empty);
    }

    [Test]
    public void TestUnexpectedException()
    {
        SyntaxTree Tree = Sample.ParseTree(Sample.SourceText);
        AnalyzerOptions FailingOptions = TestOptions.Create(propertyTable: null, Sample.TriggerPath);

        CawdCompilation Result = CawdAnalyzer.OpenCawdAnalyzer(Sample.CreateCompilation(Tree), FailingOptions);

        Assert.That(Result.GetVerificationResults(Tree), Is.Empty);
    }

    // A session can't look for the errors of a project with no key.
    [Test]
    public void TestUnexpectedExceptionInResults()
    {
        SyntaxTree Tree = Sample.ParseTree(Sample.SourceText);
        CawdCompilation Result = new(new AnalyzerSession(new TestCompilerHost()), Sample.CreateNull<ProjectKey>(), Sample.CreateCompilation(Tree));

        Assert.That(Result.GetVerificationResults(Tree), Is.Empty);
    }

    [Test]
    public void TestVerificationErrorDefaults()
    {
        VerificationError Empty = new();
        VerificationError WithDefaultArray = Empty with { AdditionalLocations = default };

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Empty.Id, Is.Empty);
        Assert.That(Empty.Severity, Is.EqualTo(DiagnosticSeverity.Hidden));
        Assert.That(Empty.Message, Is.Empty);
        Assert.That(Empty.Location, Is.EqualTo(Location.None));
        Assert.That(Empty.AdditionalLocations, Is.Empty);
        Assert.That(WithDefaultArray.AdditionalLocations, Is.EqualTo(ImmutableArray<Location>.Empty));
    }

    [Test]
    public void TestInternalDefaults()
    {
        CompilerSettings Settings = new();
        ProjectKey Key = new();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Settings.CompilerPath, Is.Empty);
        Assert.That(Settings.PipeCount, Is.EqualTo(Constants.DefaultPipeCount));
        Assert.That(Settings.ThreadCount, Is.Zero);
        Assert.That(Settings.InactivityTimeout, Is.Zero);
        Assert.That(Key.ProjectPath, Is.Empty);
        Assert.That(Key.IntermediateOutputPath, Is.Empty);
    }

    [Test]
    public void TestNullProperties()
    {
        string NullString = Sample.CreateNull<string>();
        Location NullLocation = Sample.CreateNull<Location>();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(() => new VerificationError { Id = NullString }, Throws.ArgumentNullException);
        Assert.That(() => new VerificationError { Message = NullString }, Throws.ArgumentNullException);
        Assert.That(() => new VerificationError { Location = NullLocation }, Throws.ArgumentNullException);
        Assert.That(() => new CompilerSettings { CompilerPath = NullString }, Throws.ArgumentNullException);
        Assert.That(() => new ProjectKey { ProjectPath = NullString }, Throws.ArgumentNullException);
        Assert.That(() => new ProjectKey { IntermediateOutputPath = NullString }, Throws.ArgumentNullException);
    }

    [Test]
    public void TestCompilerHost()
    {
        CompilerHost Host = CompilerHost.Instance;
        bool IsRunning = Host.IsCompilerRunning();

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(Host.InactivityTimeout, Is.EqualTo(TimeSpan.FromSeconds(15)));
        Assert.That(Host.PipeTimeout, Is.EqualTo(TimeSpan.FromSeconds(30)));
        Assert.That(Host.CancellationTimeout, Is.EqualTo(TimeSpan.FromSeconds(10)));
        Assert.That(Host.BusyTimeout, Is.EqualTo(TimeSpan.FromSeconds(Constants.BusyInterval * 10)));
        Assert.That(Host.TransferTimeout, Is.EqualTo(TimeSpan.FromSeconds(Constants.TransferTimeout)));
        Assert.That(Host.RetryDelay, Is.EqualTo(TimeSpan.FromMilliseconds(100)));
        Assert.That(Host.MaxFrameSize, Is.EqualTo(Constants.MaxFrameSize));
        Assert.That(IsRunning, Is.EqualTo(CompilerLifeCycle.IsCompilerRunning()));
        Assert.That(Host.GetPipeName(3), Is.EqualTo(PipeFormat.GetPipeName(3)));

        // An empty path is rejected by the interface before any process is started.
        Assert.That(() => Host.StartCompiler(CompilerSettings.Empty), Throws.ArgumentException);
    }

    [Test]
    public void TestClientName()
    {
        const string Prefix = "analyzer-";
        string ClientName = AnalyzerSession.ClientName;

        Assert.That(ClientName, Does.StartWith(Prefix));

        bool IsValidGuid = Guid.TryParseExact(ClientName[Prefix.Length..], "D", out Guid Suffix);

        using IDisposable Scope = Assert.EnterMultipleScope();
        Assert.That(IsValidGuid, Is.True);
        Assert.That(Suffix, Is.Not.EqualTo(Guid.Empty));
        Assert.That(AnalyzerSession.ClientName, Is.EqualTo(ClientName));
    }
}
