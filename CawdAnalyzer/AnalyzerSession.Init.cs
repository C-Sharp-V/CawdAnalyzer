namespace CSharpV.Cawd.Analyzer;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

/// <summary>
/// Runs the verification life cycle, and stores the errors of the projects.
/// </summary>
/// <param name="host">The operations on the compiler.</param>
internal sealed partial class AnalyzerSession(ICompilerHost host)
{
    #region Init
    /// <summary>
    /// Gets the session of this instance of the library.
    /// </summary>
    public static AnalyzerSession Default { get; } = new(CompilerHost.Instance);
    #endregion

    #region Properties
    /// <summary>
    /// Gets the client name used to obtain the compilation ID, different for each loaded instance of the library.
    /// </summary>
    public static string ClientName { get; } = $"analyzer-{Guid.NewGuid()}";

    /// <summary>
    /// Gets the current state.
    /// </summary>
    public SessionState State
    {
        get
        {
            lock (Lock)
                return CurrentState;
        }
    }
    #endregion

    // All the fields below are accessed with the lock held, and the lock is pulsed when there is activity.
    private readonly object Lock = new();
    private readonly Dictionary<ProjectKey, ProjectEntry> EntryTable = [];
    private readonly Stopwatch ActivityWatch = Stopwatch.StartNew();
    private SessionState CurrentState = SessionState.Active;
    private Thread? WorkerThread;

    // The last project for which there was activity. The input is released when the request is prepared.
    private ProjectInput? LastInput;
    private ProjectKey LastKey = ProjectKey.Empty;

    // The number of times there was activity, and its value when the verification started.
    private long ActivityCount;
    private long StartActivityCount;
}
