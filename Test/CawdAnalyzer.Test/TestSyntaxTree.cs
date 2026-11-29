namespace CSharpV.Cawd.Analyzer.Test;

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

// Wraps a valid syntax tree, and returns the given changes from any other tree.
internal sealed class TestSyntaxTree(SyntaxTree wrappedTree, params IEnumerable<TextChange> changes) : SyntaxTree
{
    #region Properties
    public override string FilePath => wrappedTree.FilePath;

    public override bool HasCompilationUnitRoot => wrappedTree.HasCompilationUnitRoot;

    public override int Length => wrappedTree.Length;

    public override Encoding? Encoding => wrappedTree.Encoding;

    protected override ParseOptions OptionsCore => wrappedTree.Options;
    #endregion

    public override IList<TextChange> GetChanges(SyntaxTree oldTree)
        => [.. changes];

    public override bool TryGetText([NotNullWhen(true)] out SourceText? text)
        => wrappedTree.TryGetText(out text);

    public override SourceText GetText(CancellationToken cancellationToken = default)
        => wrappedTree.GetText(cancellationToken);

    public override SyntaxTree WithChangedText(SourceText newText)
        => wrappedTree.WithChangedText(newText);

    public override IEnumerable<Diagnostic> GetDiagnostics(CancellationToken cancellationToken = default)
        => wrappedTree.GetDiagnostics(cancellationToken);

    public override IEnumerable<Diagnostic> GetDiagnostics(SyntaxNode node)
        => wrappedTree.GetDiagnostics(node);

    public override IEnumerable<Diagnostic> GetDiagnostics(SyntaxToken token)
        => wrappedTree.GetDiagnostics(token);

    public override IEnumerable<Diagnostic> GetDiagnostics(SyntaxTrivia trivia)
        => wrappedTree.GetDiagnostics(trivia);

    public override IEnumerable<Diagnostic> GetDiagnostics(SyntaxNodeOrToken nodeOrToken)
        => wrappedTree.GetDiagnostics(nodeOrToken);

    public override FileLinePositionSpan GetLineSpan(TextSpan span, CancellationToken cancellationToken = default)
        => wrappedTree.GetLineSpan(span, cancellationToken);

    public override FileLinePositionSpan GetMappedLineSpan(TextSpan span, CancellationToken cancellationToken = default)
        => wrappedTree.GetMappedLineSpan(span, cancellationToken);

    public override IEnumerable<LineMapping> GetLineMappings(CancellationToken cancellationToken = default)
        => wrappedTree.GetLineMappings(cancellationToken);

    public override bool HasHiddenRegions()
        => wrappedTree.HasHiddenRegions();

    public override IList<TextSpan> GetChangedSpans(SyntaxTree syntaxTree)
        => wrappedTree.GetChangedSpans(syntaxTree);

    public override Location GetLocation(TextSpan span)
        => wrappedTree.GetLocation(span);

    public override bool IsEquivalentTo(SyntaxTree tree, bool topLevel = false)
        => wrappedTree.IsEquivalentTo(tree, topLevel);

    public override SyntaxReference GetReference(SyntaxNode node)
        => wrappedTree.GetReference(node);

    public override SyntaxTree WithRootAndOptions(SyntaxNode root, ParseOptions options)
        => wrappedTree.WithRootAndOptions(root, options);

    public override SyntaxTree WithFilePath(string path)
        => wrappedTree.WithFilePath(path);

    protected override bool TryGetRootCore([NotNullWhen(true)] out SyntaxNode? root)
        => wrappedTree.TryGetRoot(out root);

    protected override SyntaxNode GetRootCore(CancellationToken cancellationToken)
        => wrappedTree.GetRoot(cancellationToken);

    protected override Task<SyntaxNode> GetRootAsyncCore(CancellationToken cancellationToken)
        => wrappedTree.GetRootAsync(cancellationToken);
}
