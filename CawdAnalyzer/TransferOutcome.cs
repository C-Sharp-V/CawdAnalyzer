namespace CSharpV.Cawd.Analyzer;

/// <summary>
/// The outcomes of a read from a pipe, or of a write to it.
/// </summary>
internal enum TransferOutcome
{
    /// <summary>
    /// All the bytes were transferred.
    /// </summary>
    Complete,

    /// <summary>
    /// The pipe was closed before all the bytes were transferred, or the transfer failed.
    /// </summary>
    Closed,

    /// <summary>
    /// The transfer was abandoned before all the bytes were transferred.
    /// </summary>
    Expired,
}
