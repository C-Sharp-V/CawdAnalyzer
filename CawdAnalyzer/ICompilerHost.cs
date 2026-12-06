namespace CSharpV.Cawd.Analyzer;

using System;

/// <summary>
/// Provides the operations of the analyzer on the CAWD compiler process, the names of its pipes, the timeouts of the verification life cycle and the maximum size of a request.
/// </summary>
internal interface ICompilerHost
{
    /// <summary>
    /// Gets the time without activity after which a verification starts.
    /// </summary>
    TimeSpan InactivityTimeout { get; }

    /// <summary>
    /// Gets the time after which the analyzer stops looking for a pipe.
    /// </summary>
    TimeSpan PipeTimeout { get; }

    /// <summary>
    /// Gets the time after which a request that the compiler has not received is canceled if the user is active.
    /// </summary>
    TimeSpan CancellationTimeout { get; }

    /// <summary>
    /// Gets the time without a <c>Busy</c> notification after which the analyzer abandons the verification.
    /// </summary>
    TimeSpan BusyTimeout { get; }

    /// <summary>
    /// Gets the time without a part of the result after which the analyzer decides that the compiler was interrupted.
    /// </summary>
    TimeSpan TransferTimeout { get; }

    /// <summary>
    /// Gets the delay between two attempts to open a pipe, or two checks of a timeout.
    /// </summary>
    TimeSpan RetryDelay { get; }

    /// <summary>
    /// Gets the maximum size of the frame of a request, length included.
    /// </summary>
    int MaxFrameSize { get; }

    /// <summary>
    /// Checks whether the compiler is running.
    /// </summary>
    /// <returns><see langword="true"/> if the compiler is running; otherwise, <see langword="false"/>.</returns>
    bool IsCompilerRunning();

    /// <summary>
    /// Starts the compiler, without waiting for it to be ready.
    /// </summary>
    /// <param name="settings">The path and options of the compiler.</param>
    void StartCompiler(CompilerSettings settings);

    /// <summary>
    /// Gets the name of a pipe of the compiler.
    /// </summary>
    /// <param name="pipeIndex">The index of the pipe.</param>
    /// <returns>The name of the pipe.</returns>
    string GetPipeName(int pipeIndex);
}
