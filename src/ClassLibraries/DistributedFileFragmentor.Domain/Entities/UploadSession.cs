using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Domain.ValueObjects;

namespace DistributedFileFragmentor.Domain.Entities;

/// <summary>
/// Represents a session for a file fragmentation process.
/// This entity is used to manage state and concurrency for an upload.
/// This is an Aggregate Root.
/// </summary>
public class UploadSession
{
    /// <summary>
    /// The unique identifier for this upload session.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// The SHA256 hash of the file being processed. This acts as a natural key
    /// to identify and resume sessions for the same file content.
    /// </summary>
    public FileHash FileHash { get; set; }

    /// <summary>
    /// The current status of the fragmentation process.
    /// </summary>
    public ProcessStatus Status { get; set; }

    /// <summary>
    /// The timestamp when the session was created.
    /// </summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>
    /// The timestamp when the session was last updated.
    /// </summary>
    public DateTime LastUpdatedAtUtc { get; set; }

    /// <summary>
    /// A concurrency token used for optimistic locking to prevent race conditions
    /// when multiple instances try to claim or update the same session.
    /// In EF Core, this maps to a 'rowversion' or 'timestamp' data type.
    /// </summary>
    public byte[] RowVersion { get; set; } = [];
}