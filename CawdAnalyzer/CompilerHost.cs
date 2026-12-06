namespace CSharpV.Cawd.Analyzer;

using System;
using CSharpV.Cawd.Interface;

/// <summary>
/// Provides the operations of the analyzer on the CAWD compiler, through the CAWD interface, with the timeouts of the specification.
/// </summary>
internal sealed class CompilerHost : ICompilerHost
{
    #region Init
    /// <summary>
    /// Gets the single instance of the <see cref="CompilerHost"/> class.
    /// </summary>
    public static CompilerHost Instance { get; } = new();

    private CompilerHost()
    {
    }
    #endregion

    #region Properties
    /// <inheritdoc/>
    public TimeSpan InactivityTimeout => TimeSpan.FromSeconds(15);

    /// <inheritdoc/>
    public TimeSpan PipeTimeout => TimeSpan.FromSeconds(30);

    /// <inheritdoc/>
    public TimeSpan CancellationTimeout => TimeSpan.FromSeconds(10);

    /// <inheritdoc/>
    public TimeSpan BusyTimeout => TimeSpan.FromSeconds(Constants.BusyInterval * 10);

    /// <inheritdoc/>
    public TimeSpan TransferTimeout => TimeSpan.FromSeconds(Constants.TransferTimeout);

    /// <inheritdoc/>
    public TimeSpan RetryDelay => TimeSpan.FromMilliseconds(100);

    /// <inheritdoc/>
    public int MaxFrameSize => Constants.MaxFrameSize;
    #endregion

    /// <inheritdoc/>
    public bool IsCompilerRunning()
        => CompilerLifeCycle.IsCompilerRunning();

    /// <inheritdoc/>
    public void StartCompiler(CompilerSettings settings)
        => CompilerLifeCycle.StartCompiler(settings.CompilerPath, settings.PipeCount, settings.ThreadCount, settings.InactivityTimeout);

    /// <inheritdoc/>
    public string GetPipeName(int pipeIndex)
        => PipeFormat.GetPipeName(pipeIndex);
}
