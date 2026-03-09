using DistributedFileFragmentor.Application.Abstractions.Maintenance;
using DistributedFileFragmentor.Domain.Enums;

using Mediator;

using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Features.Maintenance;

/// <summary>
/// Handler for cleaning up orphaned chunks from storage providers.
/// </summary>
public sealed class CleanupOrphanedChunksHandler : ICommandHandler<CleanupOrphanedChunksCommand, CleanupResult>
{
    private readonly IStorageProviderFactory _providerFactory;
    private readonly ICleanupService _cleanupService;
    private readonly ILogger<CleanupOrphanedChunksHandler> _logger;

    public CleanupOrphanedChunksHandler(
        IStorageProviderFactory providerFactory,
        ICleanupService cleanupService,
        ILogger<CleanupOrphanedChunksHandler> logger)
    {
        _providerFactory = providerFactory;
        _cleanupService = cleanupService;
        _logger = logger;
    }

    public async ValueTask<CleanupResult> Handle(CleanupOrphanedChunksCommand command, CancellationToken cancellationToken)
    {
        _logger.ZLogInformation($"Starting cleanup operation (DryRun: {command.DryRun}, Provider: {(command.ProviderFilter == StorageProviderType.Unknown ? "All providers" : command.ProviderFilter.ToString())})");

        var providerResults = new List<ProviderCleanupResult>();
        var providerTypes = new[] { StorageProviderType.FileSystem, StorageProviderType.Database };

        // PHASE 1: Pre-flight validation
        _logger.ZLogInformation($"Validating storage providers...");
        var validationTasks = providerTypes
            .Where(pt => command.ProviderFilter == StorageProviderType.Unknown || pt == command.ProviderFilter)
            .Select(async pt =>
            {
                var (isValid, errorMessage) = await _providerFactory.ValidateProviderAsync(pt, cancellationToken);
                return (ProviderType: pt, IsValid: isValid, ErrorMessage: errorMessage);
            });

        var validationResults = await Task.WhenAll(validationTasks).ConfigureAwait(false);

        // Check if any provider failed validation
        var failedValidations = validationResults.Where(v => !v.IsValid).ToList();
        if (failedValidations.Any())
        {
            foreach (var failure in failedValidations)
            {
                _logger.ZLogError($"Pre-flight validation failed for {failure.ProviderType}: {failure.ErrorMessage}");
                providerResults.Add(new ProviderCleanupResult(
                    failure.ProviderType, 0, 0, 0, true, $"Validation failed: {failure.ErrorMessage}"));
            }

            // If ALL providers failed validation, return early
            if (failedValidations.Count == validationResults.Length)
            {
                _logger.ZLogError($"All providers failed validation. Aborting cleanup.");
                return new CleanupResult(0, 0, providerResults);
            }
        }

        _logger.ZLogInformation($"Validation completed. Proceeding with cleanup...");

        // PHASE 2: Cleanup execution
        foreach (var providerType in providerTypes)
        {
            if (command.ProviderFilter != StorageProviderType.Unknown && providerType != command.ProviderFilter)
            {
                continue;
            }

            // Skip if validation failed
            if (failedValidations.Any(f => f.ProviderType == providerType))
            {
                continue;
            }

            _logger.ZLogInformation($"Scanning provider: {providerType}");

            // Attempt to create provider
            var provider = _providerFactory.TryCreateProvider(providerType);

            if (provider == null)
            {
                // Initialization failed (error already logged by factory)
                var errorMessage = $"Failed to initialize {providerType} provider";
                providerResults.Add(new ProviderCleanupResult(
                    providerType, 0, 0, 0, true, errorMessage));
                continue;
            }

            // Provider initialized successfully, proceed with cleanup
            try
            {
                var (orphaned, deleted, failed) = providerType switch
                {
                    StorageProviderType.FileSystem => await CleanupFileSystemAsync(command.DryRun, command.Progress, cancellationToken),
                    StorageProviderType.Database => await CleanupDatabaseAsync(command.DryRun, cancellationToken),
                    _ => (0, 0, 0)
                };

                providerResults.Add(new ProviderCleanupResult(
                    providerType, orphaned, deleted, failed));
            }
            catch (Exception ex)
            {
                _logger.ZLogError(ex, $"Cleanup failed for provider {providerType}: {ex.Message}");
                providerResults.Add(new ProviderCleanupResult(
                    providerType, 0, 0, 0, true, ex.Message));
            }
        }

        var totalOrphaned = providerResults.Where(r => !r.HasError).Sum(r => r.OrphanedCount);
        var totalDeleted = providerResults.Where(r => !r.HasError).Sum(r => r.DeletedCount);

        _logger.ZLogInformation($"Cleanup completed. Orphaned: {totalOrphaned}, Deleted: {totalDeleted}");

        // Render results
        if (command.DryRun)
        {
            _logger.ZLogInformation($"Dry run completed. Found {totalOrphaned} orphaned chunk(s).");
            if (totalOrphaned > 0)
            {
                _logger.ZLogInformation($"Run without --dry-run to delete them.");
            }
        }
        else
        {
            _logger.ZLogInformation($"Cleanup completed. Deleted {totalDeleted} orphaned chunk(s).");
        }

        // Show per-provider breakdown (all providers, including failures)
        foreach (var providerResult in providerResults)
        {
            if (providerResult.HasError)
            {
                _logger.ZLogError($"  {providerResult.ProviderType}: ERROR - {providerResult.ErrorMessage}");
            }
            else if (providerResult.FailedCount > 0)
            {
                _logger.ZLogWarning($"  {providerResult.ProviderType}: {providerResult.DeletedCount} deleted, {providerResult.FailedCount} FAILED");
            }
            else if (providerResult.OrphanedCount > 0)
            {
                _logger.ZLogInformation($"  {providerResult.ProviderType}: {providerResult.OrphanedCount} orphaned, {providerResult.DeletedCount} deleted");
            }
            else
            {
                _logger.ZLogInformation($"  {providerResult.ProviderType}: No orphaned chunks found");
            }
        }

        return new CleanupResult(totalOrphaned, totalDeleted, providerResults);
    }

    private async Task<(int Orphaned, int Deleted, int Failed)> CleanupFileSystemAsync(
        bool dryRun,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        if (dryRun)
        {
            var orphanedCount = await _cleanupService.CountOrphanedFilesAsync(progress, cancellationToken).ConfigureAwait(false);
            _logger.ZLogInformation($"Found {orphanedCount} orphaned files in filesystem (dry-run)");
            return (orphanedCount, 0, 0);
        }

        var (deleted, failed) = await _cleanupService.CleanupOrphanedFilesAsync(progress, cancellationToken).ConfigureAwait(false);

        if (failed > 0)
        {
            _logger.ZLogWarning($"FileSystem: {deleted} deleted, {failed} failed");
        }

        _logger.ZLogInformation($"Deleted {deleted} orphaned files from filesystem");
        return (deleted + failed, deleted, failed);
    }

    private async Task<(int Orphaned, int Deleted, int Failed)> CleanupDatabaseAsync(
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

            return (orphanedCount, 0, 0);
        }

        var deleted = await _cleanupService.CleanupOrphanedBlobsAsync(cancellationToken).ConfigureAwait(false);

        _logger.ZLogInformation($"Deleted {deleted} orphaned blobs from database");

        return (deleted, deleted, 0);
    }
}