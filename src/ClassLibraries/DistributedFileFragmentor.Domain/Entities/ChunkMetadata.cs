using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Domain.ValueObjects;

namespace DistributedFileFragmentor.Domain.Entities;

/// <summary>
/// Represents the metadata for a single chunk of a larger file.
/// This entity is part of the FileMetadata aggregate.
/// </summary>
public class ChunkMetadata
{
    /// <summary>
    /// The unique identifier for this chunk.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// The foreign key to the parent FileMetadata entity.
    /// </summary>
    public Guid FileMetadataId { get; set; }

    /// <summary>
    /// The zero-based index of this chunk, used for ordering during reassembly.
    /// </summary>
    public int ChunkIndex { get; set; }

    /// <summary>
    /// The size of this chunk in bytes.
    /// </summary>
    public long Size { get; set; }

    /// <summary>
    /// The SHA256 checksum of this specific chunk's content, ensuring its integrity.
    /// </summary>
    public FileHash Hash { get; set; }

    /// <summary>
    /// The storage provider type used for this chunk (e.g., "FileSystem", "Database").
    /// </summary>
    public StorageProviderType StorageProviderType { get; set; }

    /// <summary>
    /// An opaque reference or locator for the chunk within the specified storage provider.
    /// This could be a file path, a database row ID, or an object storage key.
    /// </summary>
    public StorageReference StorageReference { get; set; }

    /// <summary>
    /// Navigation property to the parent FileMetadata.
    /// </summary>
    public FileMetadata? FileMetadata { get; set; }
}