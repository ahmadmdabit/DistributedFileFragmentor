using DistributedFileFragmentor.Domain.Enums;

namespace DistributedFileFragmentor.Domain.ValueObjects;

/// <summary>
/// Represents the current state of a storage provider.
/// </summary>
/// <param name="StorageProviderType">The storage provider type.</param>
/// <param name="TotalChunksStored">The total number of chunks stored in this provider.</param>
/// <param name="TotalBytesUsed">The total bytes used by all chunks in this provider.</param>
/// <param name="UniqueFilesReferenced">The number of unique files that have chunks in this provider.</param>
/// <param name="LastModified">The timestamp of the most recent chunk operation.</param>
/// <param name="HealthStatus">The current health status of the storage provider.</param>
public record StorageStateInfo(
    StorageProviderType StorageProviderType,
    long TotalChunksStored,
    long TotalBytesUsed,
    int UniqueFilesReferenced,
    DateTime LastModified,
    StorageHealthStatus HealthStatus);