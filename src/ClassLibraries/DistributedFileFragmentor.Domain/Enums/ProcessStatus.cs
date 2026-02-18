namespace DistributedFileFragmentor.Domain.Enums;

/// <summary>
/// Defines the possible states of a file fragmentation session.
/// </summary>
public enum ProcessStatus
{
    /// <summary>
    /// The session has been created but processing has not yet begun.
    /// </summary>
    Pending = 0,

    /// <summary>
    /// The file is actively being chunked and distributed.
    /// </summary>
    Processing = 1,

    /// <summary>
    /// All chunks have been successfully distributed and metadata is committed.
    /// </summary>
    Completed = 2,

    /// <summary>
    /// The process failed and may require manual intervention or cleanup.
    /// </summary>
    Failed = 3,
}