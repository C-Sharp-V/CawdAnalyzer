namespace CSharpV.Cawd.Analyzer;

/// <summary>
/// The outcomes of a read from a pipe.
/// </summary>
internal enum ReadOutcome
{
    /// <summary>
    /// All the bytes were read.
    /// </summary>
    Complete,

    /// <summary>
    /// The pipe was closed before all the bytes were read, or reading failed.
    /// </summary>
    Closed,

    /// <summary>
    /// The read was abandoned before all the bytes were read.
    /// </summary>
    Expired,
}
