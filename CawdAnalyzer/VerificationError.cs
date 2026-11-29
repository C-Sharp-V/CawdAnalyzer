namespace CSharpV.Cawd.Analyzer;

using System;
using System.Collections.Immutable;
using System.Diagnostics;
using Microsoft.CodeAnalysis;

/// <summary>
/// Represents an error found by the verification, located in the current text of a compilation.
/// </summary>
[DebuggerDisplay("{Id,nq}: {Message,nq}")]
public sealed record VerificationError
{
    #region Properties
    /// <summary>
    /// Gets the identifier of the diagnostic in the verification result. The default is an empty string.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Id { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = string.Empty;

    /// <summary>
    /// Gets the severity of the diagnostic in the verification result. The default is <see cref="DiagnosticSeverity.Hidden"/>.
    /// </summary>
    public DiagnosticSeverity Severity { get; init; }

    /// <summary>
    /// Gets the message of the diagnostic, followed by the messages of its related locations. The default is an empty string.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Message { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = string.Empty;

    /// <summary>
    /// Gets the location of the error. The default is <see cref="Location.None"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public Location Location { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = Location.None;

    /// <summary>
    /// Gets the related locations that could be matched with the current text. The default is an empty array.
    /// </summary>
    public ImmutableArray<Location> AdditionalLocations { get; init => field = value.IsDefault ? [] : value; } = [];
    #endregion
}
