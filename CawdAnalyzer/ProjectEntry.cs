namespace CSharpV.Cawd.Analyzer;

using System.Collections.Immutable;
using System.Diagnostics;

/// <summary>
/// Represents what is kept for a project between calls.
/// </summary>
[DebuggerDisplay("{Errors.Length} error(s)")]
internal sealed class ProjectEntry
{
    #region Properties
    /// <summary>
    /// Gets or sets the fingerprint of the source text in the previous call, or <see langword="null"/> if there was no previous call. The default is <see langword="null"/>.
    /// </summary>
    public string? Fingerprint { get; set; }

    /// <summary>
    /// Gets or sets the errors of the project. The default is an empty array.
    /// </summary>
    public ImmutableArray<StoredError> Errors { get; set; } = [];
    #endregion
}
