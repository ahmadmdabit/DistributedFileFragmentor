namespace DistributedFileFragmentor.Application.Features.Maintenance;

/// <summary>
/// Result of the cleanup operation.
/// </summary>
/// <param name="TotalOrphaned">Total number of orphaned chunks found.</param>
/// <param name="TotalDeleted">Total number of orphaned chunks deleted.</param>
/// <param name="ProviderResults">Per-provider cleanup results.</param>
public sealed record CleanupResult(
    int TotalOrphaned,
    int TotalDeleted,
    IReadOnlyList<ProviderCleanupResult> ProviderResults);