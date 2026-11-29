namespace CSharpV.Cawd.Analyzer;

using System;
using System.Diagnostics;
using CSharpV.Cawd.Interface;

/// <summary>
/// Represents the path and options of the CAWD compiler, as given by the project.
/// </summary>
[DebuggerDisplay("{CompilerPath,nq}")]
internal sealed record CompilerSettings
{
    #region Init
    /// <summary>
    /// Gets the empty instance.
    /// </summary>
    public static CompilerSettings Empty { get; } = new();
    #endregion

    #region Properties
    /// <summary>
    /// Gets the full path of the compiler executable. The default is an empty string.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string CompilerPath { get; init => field = value ?? throw new ArgumentNullException(nameof(value)); } = string.Empty;

    /// <summary>
    /// Gets the number of pipes of the compiler, as given by the project. The default is <see cref="Constants.DefaultPipeCount"/>.
    /// </summary>
    public int PipeCount { get; init; } = Constants.DefaultPipeCount;

    /// <summary>
    /// Gets the number of compilation threads. The default is zero, for the default of the compiler.
    /// </summary>
    public int ThreadCount { get; init; }

    /// <summary>
    /// Gets the inactivity timeout of the compiler, in seconds. The default is zero, for the default of the compiler.
    /// </summary>
    public int InactivityTimeout { get; init; }

    /// <summary>
    /// Gets the number of pipes to look for: the compiler ignores a value of <see cref="PipeCount"/> that is out of range, and uses its default.
    /// </summary>
    public int EffectivePipeCount => PipeCount is >= 1 and <= Constants.MaxPipeCount ? PipeCount : Constants.DefaultPipeCount;
    #endregion
}
