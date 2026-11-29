namespace CSharpV.Cawd.Analyzer;

using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Provides the entry point of the library.
/// </summary>
public static class CawdAnalyzer
{
    /// <summary>
    /// Records a call to the analyzer, and gets an object that provides the errors of the compilation.
    /// </summary>
    /// <param name="compilation">The compilation.</param>
    /// <param name="options">The options of the analyzer.</param>
    /// <returns>The object that provides the errors. It has no results if the project cannot be verified.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="compilation"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    public static CawdCompilation OpenCawdAnalyzer(Compilation compilation, AnalyzerOptions options)
        => OpenCawdAnalyzer(compilation, options, AnalyzerSession.Default);

    /// <summary>
    /// Records a call to the analyzer in a session, and gets an object that provides the errors of the compilation.
    /// </summary>
    /// <param name="compilation">The compilation.</param>
    /// <param name="options">The options of the analyzer.</param>
    /// <param name="session">The session.</param>
    /// <returns>The object that provides the errors. It has no results if the project cannot be verified.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="compilation"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    internal static CawdCompilation OpenCawdAnalyzer(Compilation compilation, AnalyzerOptions options, AnalyzerSession session)
    {
        Argument.ThrowIfNull(compilation);
        Argument.ThrowIfNull(options);

        // The calling analyzer must not fail because of an unexpected exception: there are no results.
        try
        {
            return ProjectReader.TryRead(compilation, options, out ProjectInput? Input) && session.TryRecordCall(Input)
                ? new CawdCompilation(session, Input.Key, compilation)
                : CawdCompilation.Empty;
        }
        catch (Exception args) when (args is not OutOfMemoryException)
        {
            return CawdCompilation.Empty;
        }
    }
}
