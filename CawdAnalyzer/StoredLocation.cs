namespace CSharpV.Cawd.Analyzer;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

/// <summary>
/// Represents a location in a syntax tree that was sent to the CAWD compiler.
/// </summary>
/// <param name="Tree">The syntax tree that was sent.</param>
/// <param name="Span">The span in the syntax tree.</param>
internal sealed record StoredLocation(SyntaxTree Tree, TextSpan Span);
