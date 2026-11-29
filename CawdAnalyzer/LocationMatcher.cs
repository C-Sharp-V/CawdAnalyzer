namespace CSharpV.Cawd.Analyzer;

using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

/// <summary>
/// Matches the locations of errors, in the syntax trees that were sent, with the current text.
/// </summary>
internal static class LocationMatcher
{
    /// <summary>
    /// Matches a location with the current text of a project.
    /// </summary>
    /// <param name="stored">The location to match.</param>
    /// <param name="compilation">The compilation with the current text.</param>
    /// <param name="location">The location in the current text if the method returns <see langword="true"/>; otherwise, <see cref="Location.None"/>.</param>
    /// <returns><see langword="true"/> if the text at the location has not changed; otherwise, <see langword="false"/>.</returns>
    public static bool TryMatch(StoredLocation stored, Compilation compilation, out Location location)
    {
        SyntaxTree? Current = compilation.SyntaxTrees.FirstOrDefault(p => string.Equals(p.FilePath, stored.Tree.FilePath, StringComparison.Ordinal));
        location = Location.None;

        return Current is not null && TryMatch(stored, Current, out location);
    }

    /// <summary>
    /// Matches a location with the current syntax tree of its file.
    /// </summary>
    /// <param name="stored">The location to match.</param>
    /// <param name="current">The current syntax tree.</param>
    /// <param name="location">The location in the current syntax tree if the method returns <see langword="true"/>; otherwise, <see cref="Location.None"/>.</param>
    /// <returns><see langword="true"/> if the text at the location has not changed; otherwise, <see langword="false"/>.</returns>
    public static bool TryMatch(StoredLocation stored, SyntaxTree current, out Location location)
    {
        int Shift = 0;

        location = Location.None;

        foreach (TextChange Change in current.GetChanges(stored.Tree))
        {
            if (Change.Span.End < stored.Span.Start)
                Shift += (Change.NewText?.Length ?? 0) - Change.Span.Length;
            else if (Change.Span.IntersectsWith(stored.Span))
                return false;
        }

        TextSpan MatchedSpan = new(stored.Span.Start + Shift, stored.Span.Length);

        // Roslyn throws an exception when the location of a diagnostic is outside of the text.
        if (MatchedSpan.End > current.Length)
            return false;

        location = Location.Create(current, MatchedSpan);
        return true;
    }
}
