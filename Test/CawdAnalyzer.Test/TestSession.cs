namespace CSharpV.Cawd.Analyzer.Test;

using System;
using System.Collections.Immutable;
using System.IO;
using System.Threading.Tasks;
using CSharpV.Cawd.Interface;
using Microsoft.CodeAnalysis;

// Calls the analyzer as Roslyn does, with a session of its own.
internal sealed class TestSession(TestCompilerHost host)
{
    #region Init
    public TestSession()
        : this(new TestCompilerHost())
    {
    }
    #endregion

    #region Properties
    public TestCompilerHost Host => host;

    public AnalyzerSession Session { get; } = new(host);
    #endregion

    public FakeCompiler StartCompiler(Func<Stream, BufferBlock, Task> script, bool isDataRead = true)
        => new(host.GetPipeName(0), script, isDataRead);

    public ImmutableArray<VerificationError> Call(string text, string projectPath = Sample.ProjectPath)
    {
        SyntaxTree Tree = Sample.ParseTree(text);
        return Call(Sample.CreateCompilation(Tree), Tree, projectPath);
    }

    public ImmutableArray<VerificationError> Call(Compilation compilation, SyntaxTree tree, string projectPath = Sample.ProjectPath)
        => CawdAnalyzer.OpenCawdAnalyzer(compilation, TestOptions.CreateDefault(projectPath), Session).GetVerificationResults(tree);

    public bool WaitForState(SessionState state)
        => Sample.WaitFor(() => Session.State == state);

    // Verifies a text, and checks that the verification ends in the Idle state.
    public async Task<bool> VerifyAsync(string text, VerificationResult result, string projectPath = Sample.ProjectPath)
    {
        FakeCompiler Compiler = StartCompiler(FakeCompiler.Answer(result));

        await using (Compiler.ConfigureAwait(false))
        {
            _ = Call(text, projectPath);
            return Sample.WaitFor(() => Compiler.IsDisconnected) && WaitForState(SessionState.Idle);
        }
    }
}
