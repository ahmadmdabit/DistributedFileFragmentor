using System.Collections.Concurrent;

using DistributedFileFragmentor.Application.Abstractions.Maintenance;
using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Shared.Common;

using Mediator;

using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Features.Maintenance;

/// <summary>
/// Handler for cleaning up orphaned chunks from storage providers.
/// </summary>
public sealed class CleanupOrphanedChunksHandler : ICommandHandler<CleanupOrphanedChunksCommand, CleanupResult>
{
    private readonly IReadOnlyList<IStorageProvider> _storageProviders;
    private readonly ICleanupService _cleanupService;
    private readonly ILogger<CleanupOrphanedChunksHandler> _logger;

    public CleanupOrphanedChunksHandler(
        IReadOnlyList<IStorageProvider> storageProviders,
        ICleanupService cleanupService,
        ILogger<CleanupOrphanedChunksHandler> logger)
    {
        _storageProviders = storageProviders;
        _cleanupService = cleanupService;
        _logger = logger;
    }

    public async ValueTask<CleanupResult> Handle(CleanupOrphanedChunksCommand command, CancellationToken cancellationToken)
    {
        _logger.ZLogInformation($"Starting cleanup operation (DryRun: {command.DryRun}, Provider: {(command.ProviderFilter == StorageProviderType.Unknown ? "All providers" : command.ProviderFilter.ToString())})");

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = ConcurrencyConfiguration.IOBoundConcurrency,
            CancellationToken = cancellationToken
        };

        var providerResults = new ConcurrentQueue<ProviderCleanupResult>();

        // Process providers in parallel
        await Parallel.ForEachAsync(_storageProviders, parallelOptions, async (provider, ct) =>
        {
            if (command.ProviderFilter != StorageProviderType.Unknown && provider.ProviderType != command.ProviderFilter)
            {
                return;
            }

            _logger.ZLogInformation($"Scanning provider: {provider.ProviderType}");

            var (orphaned, deleted) = provider.ProviderType switch
            {
                StorageProviderType.FileSystem => await CleanupFileSystemAsync(command.DryRun, ct).ConfigureAwait(false),
                StorageProviderType.Database => await CleanupDatabaseAsync(command.DryRun, ct).ConfigureAwait(false),
                _ => (0, 0)
            };

            providerResults.Enqueue(new ProviderCleanupResult(provider.ProviderType, orphaned, deleted));
        }).ConfigureAwait(false);

        var results = providerResults.ToList();
        var totalOrphaned = results.Sum(r => r.OrphanedCount);
        var totalDeleted = results.Sum(r => r.DeletedCount);

        _logger.ZLogInformation($"Cleanup completed. Orphaned: {totalOrphaned}, Deleted: {totalDeleted}");

        return new CleanupResult(totalOrphaned, totalDeleted, results);
    }

    private async Task<(int Orphaned, int Deleted)> CleanupFileSystemAsync(
        bool dryRun,
        CancellationToken cancellationToken)
    {
        if (dryRun)
        {
            var orphanedCount = await _cleanupService.CountOrphanedFilesAsync(cancellationToken).ConfigureAwait(false);
            _logger.ZLogInformation($"Found {orphanedCount} orphaned files in filesystem (dry-run)");
            return (orphanedCount, 0);
        }

        var deleted = await _cleanupService.CleanupOrphanedFilesAsync(cancellationToken).ConfigureAwait(false);
        _logger.ZLogInformation($"Deleted {deleted} orphaned files from filesystem");
        return (deleted, deleted);
    }

    private async Task<(int Orphaned, int Deleted)> CleanupDatabaseAsync(
        bool dryRun,
        CancellationToken cancellationToken)
    {
        if (dryRun)
        {
            var orphanedCount = await _cleanupService.CountOrphanedBlobsAsync(cancellationToken).ConfigureAwait(false);

            if (orphanedCount > 0)
            {
                _logger.ZLogInformation($"Found {orphanedCount} orphaned blobs in database (dry-run)");
            }

            return (orphanedCount, 0);
        }

        var deleted = await _cleanupService.CleanupOrphanedBlobsAsync(cancellationToken).ConfigureAwait(false);

        _logger.ZLogInformation($"Deleted {deleted} orphaned blobs from database");

        return (deleted, deleted);
    }
}