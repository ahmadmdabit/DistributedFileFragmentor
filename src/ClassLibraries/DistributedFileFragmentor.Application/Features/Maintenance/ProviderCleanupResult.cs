using DistributedFileFragmentor.Domain.Enums;

namespace DistributedFileFragmentor.Application.Features.Maintenance;

/// <summary>
/// Cleanup result for a specific storage provider.
/// </summary>
/// <param name="ProviderType">The storage provider type.</param>
/// <param name="OrphanedCount">Number of orphaned chunks found in this provider.</param>
/// <param name="DeletedCount">Number of orphaned chunks deleted from this provider.</param>
/// <param name="FailedCount">Number of orphaned chunks that failed to delete (partial failure tracking).</param>
/// <param name="HasError">Indicates if the cleanup operation failed for this provider.</param>
/// <param name="ErrorMessage">Error message if the operation failed; null if successful.</param>
public sealed record ProviderCleanupResult(
    StorageProviderType ProviderType,
    int OrphanedCount,
    int DeletedCount,
    int FailedCount = 0,
    bool HasError = false,
    string? ErrorMessage = null);