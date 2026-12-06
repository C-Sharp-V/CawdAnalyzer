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
    /// Looking for a pipe.
    /// </summary>
    LookingForPipe,

    /// <summary>
    /// Sending the request, in blocks.
    /// </summary>
    SendingRequest,

    /// <summary>
    /// Waiting until the compiler acknowledges the request.
    /// </summary>
    WaitingForReceived,

    /// <summary>
    /// Waiting until the compiler has verified the code base.
    /// </summary>
    WaitingForVerification,

    /// <summary>
    /// Receiving the result, in parts.
    /// </summary>
    ReceivingResult,

    /// <summary>
    /// Storing the errors of the result.
    /// </summary>
    GotResult,

    /// <summary>
    /// No longer verifying.
    /// </summary>
    Stop,
}
