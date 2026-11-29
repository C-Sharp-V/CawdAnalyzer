namespace CSharpV.Cawd.Analyzer;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using CSharpV.Cawd.Interface;
using Microsoft.CodeAnalysis;

/// <summary>
/// Creates the errors to store from a verification result.
/// </summary>
internal static class ErrorFactory
{
    /// <summary>
    /// Creates the errors to store.
    /// </summary>
    /// <param name="result">The verification result.</param>
    /// <param name="sentTrees">The syntax trees that were sent.</param>
    /// <returns>The errors.</returns>
    public static ImmutableArray<StoredError> Create(VerificationResult result, IEnumerable<SyntaxTree> sentTrees)
    {
        Dictionary<string, SyntaxTree> TreeTable = new(StringComparer.Ordinal);

        foreach (SyntaxTree Tree in sentTrees)
            if (Tree.FilePath.Length > 0)
                TreeTable[Tree.FilePath] = Tree;

        ImmutableArray<StoredError>.Builder Builder = ImmutableArray.CreateBuilder<StoredError>();

        foreach (VerificationDiagnostic Diagnostic in result.Diagnostics)
            if (Diagnostic.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning && TryLocate(TreeTable, Diagnostic.Location, out StoredLocation? Location))
                Builder.Add(new StoredError(Diagnostic.Id, Diagnostic.Severity, GetMessage(Diagnostic), Location, GetRelatedLocations(TreeTable, Diagnostic)));

        return Builder.ToImmutable();
    }

    private static string GetMessage(VerificationDiagnostic diagnostic)
        => string.Concat([diagnostic.Message, .. diagnostic.RelatedLocations.Select(p => $" Related: {p.Message}")]);

    private static ImmutableArray<StoredLocation> GetRelatedLocations(Dictionary<string, SyntaxTree> treeTable, VerificationDiagnostic diagnostic)
    {
        ImmutableArray<StoredLocation>.Builder Builder = ImmutableArray.CreateBuilder<StoredLocation>();

        foreach (RelatedLocation Related in diagnostic.RelatedLocations)
            if (TryLocate(treeTable, Related.Location, out StoredLocation? Location))
                Builder.Add(Location);

        return Builder.ToImmutable();
    }

    // A span outside of the text that was sent is not valid.
    private static bool TryLocate(Dictionary<string, SyntaxTree> treeTable, SourceSpan span, [NotNullWhen(true)] out StoredLocation? location)
    {
        location = treeTable.TryGetValue(span.FilePath, out SyntaxTree? Tree) && span.Span.End <= Tree.Length
            ? new StoredLocation(Tree, span.Span)
            : null;

        return location is not null;
    }
}
