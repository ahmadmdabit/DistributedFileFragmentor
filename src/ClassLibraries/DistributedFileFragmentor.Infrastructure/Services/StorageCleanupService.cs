using System.Runtime.CompilerServices;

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

    // Progress reporting configuration
    private DateTime lastProgressReport = DateTime.UtcNow;
    private const int ProgressReportInterval = 1000; // Report every 1000 files
    private static readonly TimeSpan ProgressTimeInterval = TimeSpan.FromSeconds(10); // Or every 10 seconds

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
    public async ValueTask<int> CountOrphanedFilesAsync(IProgress<int>? progress, CancellationToken cancellationToken)
    {
        var (deleted, _) = await ProcessFileSystemBatchAsync(dryRun: true, progress, cancellationToken).ConfigureAwait(false);
        return deleted;
    }

    /// <inheritdoc/>
    public async ValueTask<(int Deleted, int Failed)> CleanupOrphanedFilesAsync(IProgress<int>? progress, CancellationToken cancellationToken)
    {
        return await ProcessFileSystemBatchAsync(dryRun: false, progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Core logic for filesystem cleanup.
    /// Iterates files in batches, verifies against DB, and deletes orphans.
    /// FIX C3: Batched processing ensures constant memory usage regardless of dataset size.
    /// FIX C4: Apply consistent path resolution logic matching FileSystemStorageProvider.
    /// FIX C5: Throw exception on path failure instead of silently returning 0 (distinguishes "no orphans" from "operation failed").
    /// </summary>
    private async ValueTask<(int Deleted, int Failed)> ProcessFileSystemBatchAsync(
        bool dryRun, 
        IProgress<int>? progress, 
        CancellationToken cancellationToken)
    {
        var configPath = _fileSystemOptions.Value.BasePath;
        
        // Apply same resolution logic as FileSystemStorageProvider
        // Resolve relative paths to absolute paths using AppContext.BaseDirectory
        var basePath = string.IsNullOrWhiteSpace(configPath)
            ? Path.Combine(AppContext.BaseDirectory, "FileStorageChunks")
            : Path.IsPathRooted(configPath)
                ? configPath
                : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, configPath));
        
        if (!Directory.Exists(basePath))
        {
            throw new DirectoryNotFoundException($"FileSystem base path not found or inaccessible: {basePath}");
        }

        var totalProcessed = 0;
        var totalFailed = 0;
        var batch = new List<(string Path, Guid Id)>(BatchSize);
        lastProgressReport = DateTime.UtcNow;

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
                    var (processed, failed) = await ProcessBatchAsync(context, batch, dryRun, cancellationToken).ConfigureAwait(false);
                    totalProcessed += processed;
                    totalFailed += failed;
                    batch.Clear();
                    
                    // Report progress
                    ReportProgress(progress, totalProcessed);
                }
            }
        }

        // Process remaining items
        if (batch.Count > 0)
        {
            var (processed, failed) = await ProcessBatchAsync(context, batch, dryRun, cancellationToken).ConfigureAwait(false);
            totalProcessed += processed;
            totalFailed += failed;
            
            // Final progress report
            ReportProgress(progress, totalProcessed, force: true);
        }

        return (totalProcessed, totalFailed);
    }

    private async Task<(int Deleted, int Failed)> ProcessBatchAsync(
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
            return (0, 0);
        }

        if (dryRun)
        {
            return (orphansToDelete.Count, 0);
        }

        // Hybrid approach: Parallel file deletion with controlled concurrency
        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = DeletionParallelism,
            CancellationToken = cancellationToken
        };

        var deleted = 0;
        var failed = 0;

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
                Interlocked.Increment(ref failed);
                
                // Safely get file info (file may be deleted/inaccessible)
                var fileInfo = TryGetFileInfo(item.Path);
                var sizeInfo = fileInfo != null ? $"{fileInfo.Length} bytes" : "unknown size";
                
                _logger.ZLogError(ex, 
                    $"Failed to delete chunk file | ID: {item.Id} | Path: {item.Path} | Size: {sizeInfo} | Error: {ex.GetType().Name}");
            }

            await ValueTask.CompletedTask;
        }).ConfigureAwait(false);

        if (failed > 0)
        {
            _logger.ZLogWarning($"Partial deletion: {deleted} deleted, {failed} failed");
        }

        return (deleted, failed);
    }

    /// <summary>
    /// Reports progress at configurable intervals to avoid excessive logging.
    /// Reports every 1000 files OR every 10 seconds, whichever comes first.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ReportProgress(IProgress<int>? progress, int totalProcessed, bool force = false)
    {
        if (progress == null) return;
        
        var now = DateTime.UtcNow;
        var shouldReport = force || 
                          totalProcessed % ProgressReportInterval == 0 || 
                          (now - lastProgressReport) >= ProgressTimeInterval;
        
        if (shouldReport)
        {
            progress.Report(totalProcessed); // Progress logging now delegated to SimpleProgressReporter.Report()
            lastProgressReport = now;
        }
    }

    /// <summary>
    /// Safely retrieves file information without throwing exceptions.
    /// Used for error logging when file may be deleted or inaccessible.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static FileInfo? TryGetFileInfo(string path)
    {
        try
        {
            return new FileInfo(path);
        }
        catch
        {
            return null;
        }
    }
}