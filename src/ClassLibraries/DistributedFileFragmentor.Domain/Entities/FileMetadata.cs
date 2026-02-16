using DistributedFileFragmentor.Domain.ValueObjects;

namespace DistributedFileFragmentor.Domain.Entities;

/// <summary>
/// Represents the metadata for an original file that has been fragmented.
/// This is an Aggregate Root.
/// </summary>
public class FileMetadata
{
    /// <summary>
    /// The unique identifier for the fragmented file record.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// The original name of the file before fragmentation.
    /// </summary>
    public string OriginalFileName { get; set; } = string.Empty;

    /// <summary>
    /// The total size of the original file in bytes.
    /// </summary>
    public long OriginalFileSize { get; set; }

    /// <summary>
    /// The SHA256 checksum of the entire original file, used for final integrity verification.
    /// </summary>
    public FileHash Hash { get; set; }

    /// <summary>
    /// The total number of chunks this file was split into.
    /// </summary>
    public int TotalChunks { get; set; }

    /// <summary>
    /// The timestamp when the file was first processed.
    /// </summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>
    /// A collection of metadata for each chunk belonging to this file.
    /// </summary>
    public ICollection<ChunkMetadata> Chunks { get; set; } = [];
}