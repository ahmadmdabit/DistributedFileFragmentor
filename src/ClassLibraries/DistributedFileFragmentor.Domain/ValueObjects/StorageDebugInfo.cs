using DistributedFileFragmentor.Domain.Enums;

namespace DistributedFileFragmentor.Domain.ValueObjects;

/// <summary>
/// Represents detailed debug information about a storage provider.
/// </summary>
/// <param name="StorageProviderType">The storage provider type.</param>
/// <param name="TotalChunks">Total number of chunks stored.</param>
/// <param name="TotalBytes">Total bytes used by all chunks.</param>
/// <param name="AverageChunkSize">Average size per chunk in bytes.</param>
/// <param name="LargestChunk">Size of the largest chunk in bytes.</param>
/// <param name="SmallestChunk">Size of the smallest chunk in bytes.</param>
/// <param name="ChunkSizeDistribution">Distribution of chunks by size ranges.</param>
/// <param name="QueryExecutedAt">Timestamp when the debug query was executed.</param>
public record StorageDebugInfo(
    StorageProviderType StorageProviderType,
    long TotalChunks,
    long TotalBytes,
    long AverageChunkSize,
    long LargestChunk,
    long SmallestChunk,
    IReadOnlyDictionary<string, int> ChunkSizeDistribution,
    DateTime QueryExecutedAt);