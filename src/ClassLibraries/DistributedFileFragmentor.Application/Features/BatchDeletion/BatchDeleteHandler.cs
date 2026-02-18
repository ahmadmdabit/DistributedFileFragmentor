using DistributedFileFragmentor.Application.Features.Deletion;
using DistributedFileFragmentor.Shared.Common;

using Mediator;

using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Features.BatchDeletion;

/// <summary>
/// Handles batch deletion of multiple files.
/// Processes each file in parallel with concurrency limited by semaphore.
/// </summary>
public sealed class BatchDeleteHandler : ICommandHandler<BatchDeleteCommand, BatchDeleteResult>
{
    private readonly IMediator _mediator;
    private readonly ILogger<BatchDeleteHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="BatchDeleteHandler"/> class.
    /// </summary>
    /// <param name="mediator">The mediator for sending deletion commands.</param>
    /// <param name="logger">The logger for recording batch operation events.</param>
    public BatchDeleteHandler(IMediator mediator, ILogger<BatchDeleteHandler> logger)
    {
        _mediator = mediator;
        _logger = logger;
    }

    /// <summary>
    /// Handles the batch deletion command.
    /// Processes multiple files in parallel with concurrency limited by semaphore.
    /// </summary>
    /// <param name="command">The batch deletion command containing file IDs.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task that represents the asynchronous operation. The task result contains aggregated deletion metrics.</returns>
    public async ValueTask<BatchDeleteResult> Handle(BatchDeleteCommand command, CancellationToken cancellationToken)
    {
        var fileIds = command.FileIds;
        var fileCount = fileIds.TryGetNonEnumeratedCount(out var count) ? count : fileIds.Count();
        _logger.ZLogInformation($"Starting batch deletion for {fileCount} files.");

        var progress = command.Progress;
        var successCount = 0;
        var failureCount = 0;
        var totalChunksDeleted = 0;
        var processedCount = 0;

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = ConcurrencyConfiguration.BatchConcurrency,
            CancellationToken = cancellationToken
        };

        try
        {
            await Parallel.ForEachAsync(fileIds, parallelOptions, async (fileId, ct) =>
            {
                try
                {
                    var result = await _mediator.Send(new DeleteFileCommand(fileId), ct).ConfigureAwait(false);
                    if (result.Success)
                    {
                        _logger.ZLogInformation($"Successfully deleted file {fileId} with {result.ChunksDeleted} chunks");
                        Interlocked.Increment(ref successCount);
                        Interlocked.Add(ref totalChunksDeleted, result.ChunksDeleted);
                    }
                    else
                    {
                        _logger.ZLogWarning($"Failed to delete file {fileId}: {result.ErrorMessage}");
                        Interlocked.Increment(ref failureCount);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.ZLogError(ex, $"Exception occurred while deleting file {fileId} during batch operation.");
                    Interlocked.Increment(ref failureCount);
                }
                finally
                {
                    progress?.Report(Interlocked.Increment(ref processedCount));
                }
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _logger.ZLogWarning($"Batch deletion was cancelled.");
            throw;
        }

        _logger.ZLogInformation(
            $"Batch deletion completed. Total: {fileCount}, Successful: {successCount}, Failed: {failureCount}, Chunks Deleted: {totalChunksDeleted}");

        return new BatchDeleteResult(fileCount, successCount, failureCount, totalChunksDeleted);
    }
}