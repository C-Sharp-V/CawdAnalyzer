namespace CSharpV.Cawd.Analyzer;

/// <summary>
/// The states of the verification life cycle.
/// </summary>
internal enum SessionState
{
    /// <summary>
    /// Waiting for activity.
    /// </summary>
    Idle,

    /// <summary>
    /// Waiting until there is no more activity.
    /// </summary>
    Active,

    /// <summary>
    /// Starting a verification.
    /// </summary>
    Inactive,

    /// <summary>
    /// Looking for a pipe and sending the request.
    /// </summary>
    LookingForPipe,

    /// <summary>
    /// Waiting until the compiler acknowledges the request.
    /// </summary>
    WaitingForReceived,

    /// <summary>
    /// Waiting until the compiler has verified the code base.
    /// </summary>
    WaitingForVerification,

    /// <summary>
    /// Reading the result.
    /// </summary>
    GotResult,

    /// <summary>
    /// No longer verifying.
    /// </summary>
    Stop,
}
