namespace CSharpV.Cawd.Analyzer;

using System;
using System.Diagnostics;

/// <summary>
/// Represents what identifies a project.
/// </summary>
[DebuggerDisplay("{ProjectPath,nq} ({IntermediateOutputPath,nq})")]
internal sealed record ProjectKey
{
    #region Init
    /// <summary>
    /// Gets the empty instance.
    /// </summary>
    public static ProjectKey Empty { get; } = new();
    #endregion

    #region Properties
    /// <summary>
    /// Gets the full path of the project file. The default is an empty string.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string ProjectPath { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = string.Empty;

    /// <summary>
    /// Gets the intermediate output path of the project. The default is an empty string.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string IntermediateOutputPath { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = string.Empty;
    #endregion
}
