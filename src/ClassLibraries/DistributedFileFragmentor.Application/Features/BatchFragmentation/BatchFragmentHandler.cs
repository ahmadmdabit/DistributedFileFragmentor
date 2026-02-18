using System.Collections.Concurrent;

using DistributedFileFragmentor.Application.Features.Fragmentation;
using DistributedFileFragmentor.Shared.Common;

using Mediator;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Features.BatchFragmentation;

/// <summary>
/// Handles batch fragmentation of multiple files.
/// Processes each file in parallel with isolated scopes to prevent DbContext concurrency issues.
/// </summary>
public sealed class BatchFragmentHandler : ICommandHandler<BatchFragmentCommand, BatchFragmentResult>
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BatchFragmentHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="BatchFragmentHandler"/> class.
    /// </summary>
    /// <param name="scopeFactory">Factory for creating service scopes for parallel operations.</param>
    /// <param name="logger">The logger for recording batch operation events.</param>
    public BatchFragmentHandler(IServiceScopeFactory scopeFactory, ILogger<BatchFragmentHandler> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Handles the batch fragmentation command.
    /// Processes multiple files in parallel with concurrency limited by semaphore.
    /// </summary>
    /// <param name="command">The batch fragmentation command containing file paths.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task containing the batch operation results.</returns>
    public async ValueTask<BatchFragmentResult> Handle(BatchFragmentCommand command, CancellationToken cancellationToken)
    {
        var filePaths = command.FilePaths;
        var fileCount = filePaths.TryGetNonEnumeratedCount(out var count) ? count : filePaths.Count();
        _logger.ZLogInformation($"Starting batch fragmentation for {fileCount} files.");

        var progress = command.Progress;
        var processedCount = 0;
        
        var successfulFiles = new ConcurrentDictionary<string, Guid>();
        var failedFiles = new ConcurrentDictionary<string, string>();

        // Limit concurrent file operations to prevent nested parallelism explosion
        // BatchConcurrency is tuned to avoid (N files × M chunks) resource contention
        using var semaphore = new SemaphoreSlim(ConcurrencyConfiguration.BatchConcurrency);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var tasks = filePaths.Select(async filePath =>
        {
            await semaphore.WaitAsync(linkedCts.Token).ConfigureAwait(false);
            try
            {
                // Create isolated scope for each parallel operation to prevent DbContext sharing
                await using var scope = _scopeFactory.CreateAsyncScope();
                var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
                
                var fileId = await mediator.Send(new FragmentFileCommand(filePath), linkedCts.Token).ConfigureAwait(false);
                successfulFiles.TryAdd(filePath, fileId);
                _logger.ZLogInformation($"Successfully processed file '{filePath}' with FileId: {fileId}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failedFiles.TryAdd(filePath, ex.Message);
                _logger.ZLogError(ex, $"Failed to process file '{filePath}' during batch operation.");
            }
            finally
            {
                semaphore.Release();
                progress?.Report(Interlocked.Increment(ref processedCount));
            }
        });

        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            await linkedCts.CancelAsync().ConfigureAwait(false);
            throw;
        }

        _logger.ZLogInformation($"Batch fragmentation completed. Successful: {successfulFiles.Count}, Failed: {failedFiles.Count}");

        return new BatchFragmentResult(successfulFiles, failedFiles);
    }
}