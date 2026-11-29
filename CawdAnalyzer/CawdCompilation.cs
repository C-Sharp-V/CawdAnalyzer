namespace CSharpV.Cawd.Analyzer;

using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

/// <summary>
/// Represents a compilation for which the analyzer was called.
/// </summary>
public sealed class CawdCompilation
{
    #region Init
    /// <summary>
    /// Gets the instance for a compilation that has no results.
    /// </summary>
    internal static CawdCompilation Empty { get; } = new(AnalyzerSession.Default, ProjectKey.Empty, compilation: null);

    /// <summary>
    /// Initializes a new instance of the <see cref="CawdCompilation"/> class.
    /// </summary>
    /// <param name="session">The session that stores the errors.</param>
    /// <param name="key">The identification of the project.</param>
    /// <param name="compilation">The compilation, or <see langword="null"/> if there are no results.</param>
    internal CawdCompilation(AnalyzerSession session, ProjectKey key, Compilation? compilation)
    {
        Session = session;
        Key = key;
        Compilation = compilation;
    }
    #endregion

    /// <summary>
    /// Gets the errors located in a syntax tree of the compilation.
    /// </summary>
    /// <param name="syntaxTree">The syntax tree.</param>
    /// <returns>The errors, or an empty array if there are none or if the syntax tree doesn't belong to the compilation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="syntaxTree"/> is <see langword="null"/>.</exception>
    public ImmutableArray<VerificationError> GetVerificationResults(SyntaxTree syntaxTree)
    {
        Argument.ThrowIfNull(syntaxTree);

        // The calling analyzer must not fail because of an unexpected exception: there are no results.
        try
        {
            return Compilation is not null && Compilation.ContainsSyntaxTree(syntaxTree)
                ? Session.GetErrors(Key, Compilation, syntaxTree)
                : [];
        }
        catch (Exception args) when (args is not OutOfMemoryException)
        {
            return [];
        }
    }

    private readonly AnalyzerSession Session;
    private readonly ProjectKey Key;
    private readonly Compilation? Compilation;
}
