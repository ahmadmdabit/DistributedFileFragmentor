using DistributedFileFragmentor.Application.Abstractions.Maintenance;
using DistributedFileFragmentor.Infrastructure.Configuration;
using DistributedFileFragmentor.Infrastructure.Data;
using DistributedFileFragmentor.Shared.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ZLogger;

namespace DistributedFileFragmentor.Infrastructure.Services;

/// <summary>
/// <para>Infrastructure layer implementation of storage cleanup operations.</para>
/// <para>
/// DESIGN PATTERN: Dependency Inversion
/// - Application layer (CleanupOrphanedChunksHandler) depends on ICleanupService abstraction
/// - Infrastructure layer provides concrete implementation
/// - Maintains Clean Architecture: Application doesn't know about storage implementation details
/// </para>
/// <para>
/// ENCAPSULATION:
/// - Direct access to internal ChunkBlob DbSet and filesystem configuration
/// - Type-safe LINQ queries (no raw SQL strings)
/// - Proper transaction handling via SaveChangesAsync
/// - Filesystem operations with proper error handling
/// </para>
/// <para>
/// USAGE:
/// - Registered in DI as scoped service
/// - Injected into CleanupOrphanedChunksHandler
/// - Called for both dry-run (count) and actual cleanup (delete)
/// </para>
/// </summary>
internal class StorageCleanupService : ICleanupService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly IOptions<FileSystemStorageOptions> _fileSystemOptions;
    private readonly ILogger<StorageCleanupService> _logger;

    // Batch size for filesystem verification to balance DB round-trips vs memory usage
    private const int BatchSize = 1000;
    
    // Parallelism for file deletion within a batch (tune based on disk type: 4 for SSD, 2 for HDD)
    private const int DeletionParallelism = 4;

    public StorageCleanupService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        IOptions<FileSystemStorageOptions> fileSystemOptions,
        ILogger<StorageCleanupService> logger)
    {
        _dbContextFactory = dbContextFactory;
        _fileSystemOptions = fileSystemOptions;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async ValueTask<int> CountOrphanedBlobsAsync(CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        // Efficient SQL COUNT using NOT EXISTS
        return await context.ChunkBlobs
            .AsNoTracking()
            .CountAsync(
                cb => !context.ChunkMetadata.Any(cm => cm.Id == cb.Id),
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask<int> CleanupOrphanedBlobsAsync(CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        // FIX C1: Use ExecuteDeleteAsync for server-side deletion.
        // No data is loaded into application memory.
        var deleted = await context.ChunkBlobs
            .Where(cb => !context.ChunkMetadata.Any(cm => cm.Id == cb.Id))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        return deleted;
    }

    /// <inheritdoc/>
    public async ValueTask<int> CountOrphanedFilesAsync(CancellationToken cancellationToken)
    {
        return await ProcessFileSystemBatchAsync(dryRun: true, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask<int> CleanupOrphanedFilesAsync(CancellationToken cancellationToken)
    {
        return await ProcessFileSystemBatchAsync(dryRun: false, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Core logic for filesystem cleanup.
    /// Iterates files in batches, verifies against DB, and deletes orphans.
    /// FIX C3: Batched processing ensures constant memory usage regardless of dataset size.
    /// </summary>
    private async ValueTask<int> ProcessFileSystemBatchAsync(bool dryRun, CancellationToken cancellationToken)
    {
        var basePath = _fileSystemOptions.Value.BasePath;
        if (string.IsNullOrEmpty(basePath) || !Directory.Exists(basePath))
        {
            _logger.ZLogWarning($"FileSystem base path not found or inaccessible");
            return 0;
        }

        var totalProcessed = 0;
        var batch = new List<(string Path, Guid Id)>(BatchSize);

        // Use a separate DbContext for the batch verification loop
        await using var context = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        // EnumerateFiles is lazy. We buffer 'BatchSize' items then process them.
        foreach (var filePath in Directory.EnumerateFiles(basePath, "*.dff", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var fileName = Path.GetFileNameWithoutExtension(filePath);
            if (Guid.TryParse(fileName, out var chunkId))
            {
                batch.Add((filePath, chunkId));

                if (batch.Count >= BatchSize)
                {
                    totalProcessed += await ProcessBatchAsync(context, batch, dryRun, cancellationToken).ConfigureAwait(false);
                    batch.Clear();
                }
            }
        }

        // Process remaining items
        if (batch.Count > 0)
        {
            totalProcessed += await ProcessBatchAsync(context, batch, dryRun, cancellationToken).ConfigureAwait(false);
        }

        return totalProcessed;
    }

    private async Task<int> ProcessBatchAsync(
        AppDbContext context,
        List<(string Path, Guid Id)> batch,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        var batchIds = batch.Select(x => x.Id).ToList();

        // Query DB: Which of these IDs actually exist?
        // We select only the IDs that ARE valid.
        var validIds = await context.ChunkMetadata
            .AsNoTracking()
            .Where(cm => batchIds.Contains(cm.Id))
            .Select(cm => cm.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Use a HashSet for O(1) lookup during the diff
        var validIdSet = new HashSet<Guid>(validIds);

        // Identify orphans (files NOT in the valid set)
        var orphansToDelete = batch.Where(x => !validIdSet.Contains(x.Id)).ToList();

        if (orphansToDelete.Count == 0)
        {
            return 0;
        }

        if (dryRun)
        {
            return orphansToDelete.Count;
        }

        // Hybrid approach: Parallel file deletion with controlled concurrency
        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = DeletionParallelism,
            CancellationToken = cancellationToken
        };

        var deleted = 0;

        await Parallel.ForEachAsync(orphansToDelete, parallelOptions, async (item, ct) =>
        {
            try
            {
                File.Delete(item.Path);
                Interlocked.Increment(ref deleted);
                _logger.ZLogDebug($"Deleted orphaned chunk file: {item.Id}");
            }
            catch (Exception ex)
            {
                _logger.ZLogError(ex, $"Failed to delete chunk file: {item.Id}");
            }

            await ValueTask.CompletedTask;
        }).ConfigureAwait(false);

        return deleted;
    }
}