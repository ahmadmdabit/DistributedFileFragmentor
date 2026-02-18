using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Domain.ValueObjects;

namespace DistributedFileFragmentor.Application.Features.StorageExploration;

/// <summary>
/// Result containing storage state information for one or more providers.
/// </summary>
/// <param name="Providers">Collection of storage provider states.</param>
/// <param name="TotalChunksAcrossAllProviders">Total chunks across all providers.</param>
/// <param name="TotalBytesAcrossAllProviders">Total bytes used across all providers.</param>
/// <param name="QueryExecutedAt">Timestamp when the query was executed.</param>
/// <param name="DebugInfo">Optional debug information for each provider.</param>
/// <param name="FileMetadata">Optional list of file metadata for detailed exploration.</param>
public record StorageExplorationResult(
    IReadOnlyList<StorageStateInfo> Providers,
    long TotalChunksAcrossAllProviders,
    long TotalBytesAcrossAllProviders,
    DateTime QueryExecutedAt,
    IReadOnlyDictionary<StorageProviderType, StorageDebugInfo>? DebugInfo = null,
    IReadOnlyList<FileMetadataInfo>? FileMetadata = null);