using DistributedFileFragmentor.Domain.Enums;

namespace DistributedFileFragmentor.Application.Features.Maintenance;

/// <summary>
/// Cleanup result for a specific storage provider.
/// </summary>
/// <param name="ProviderType">The storage provider type.</param>
/// <param name="OrphanedCount">Number of orphaned chunks found in this provider.</param>
/// <param name="DeletedCount">Number of orphaned chunks deleted from this provider.</param>
public sealed record ProviderCleanupResult(
    StorageProviderType ProviderType,
    int OrphanedCount,
    int DeletedCount);