namespace CSharpV.Cawd.Analyzer.Test;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using CSharpV.Cawd.Interface;

// Uses pipe names of its own, so that the tests never connect to a CAWD compiler running on the machine.
internal sealed class TestCompilerHost : ICompilerHost
{
    #region Properties
    public TimeSpan InactivityTimeout { get; init; } = TimeSpan.FromMilliseconds(50);

    public TimeSpan PipeTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan CancellationTimeout { get; init; } = TimeSpan.FromMilliseconds(300);

    public TimeSpan BusyTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan TransferTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromMilliseconds(10);

    public int MaxFrameSize { get; init; } = Constants.MaxFrameSize;

    public bool IsRunning { get; init; }

    public bool IsFailing { get; init; }

    public IReadOnlyCollection<CompilerSettings> StartList => StartQueue;

    public IReadOnlyCollection<int> PipeIndexList => PipeIndexQueue;

    // The worker thread, as seen when it checks whether the compiler is running.
    public Thread? WorkerThread { get; private set; }

    public string PipeNamePrefix { get; } = $"CawdAnalyzer.Test-{Guid.NewGuid():N}-#";
    #endregion

    // The action is called once, by the worker thread in the Inactive state, the next time it checks whether the compiler is running.
    public void OnNextCompilerCheck(Action action)
        => NextCheckAction = action;

    public bool IsCompilerRunning()
    {
        WorkerThread = Thread.CurrentThread;
        Interlocked.Exchange(ref NextCheckAction, null)?.Invoke();
        return IsFailing ? throw new NotSupportedException() : IsRunning;
    }

    public void StartCompiler(CompilerSettings settings)
        => StartQueue.Enqueue(settings);

    public string GetPipeName(int pipeIndex)
    {
        PipeIndexQueue.Enqueue(pipeIndex);
        return $"{PipeNamePrefix}{pipeIndex.ToString(CultureInfo.InvariantCulture)}";
    }

    private readonly ConcurrentQueue<CompilerSettings> StartQueue = [];
    private readonly ConcurrentQueue<int> PipeIndexQueue = [];
    private Action? NextCheckAction;
}
