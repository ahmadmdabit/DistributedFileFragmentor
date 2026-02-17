using DistributedFileFragmentor.Application.Features.Fragmentation;
using DistributedFileFragmentor.Shared.Common;

using Mediator;

using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Features.BatchFragmentation;

/// <summary>
/// Handles batch fragmentation of multiple files.
/// Processes each file sequentially and logs success/failure metrics.
/// </summary>
public sealed class BatchFragmentHandler : ICommandHandler<BatchFragmentCommand>
{
    private readonly IMediator _mediator;
    private readonly ILogger<BatchFragmentHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="BatchFragmentHandler"/> class.
    /// </summary>
    /// <param name="mediator">The mediator for sending fragmentation commands.</param>
    /// <param name="logger">The logger for recording batch operation events.</param>
    public BatchFragmentHandler(IMediator mediator, ILogger<BatchFragmentHandler> logger)
    {
        _mediator = mediator;
        _logger = logger;
    }

    /// <summary>
    /// Handles the batch fragmentation command.
    /// Processes multiple files in parallel with concurrency limited by semaphore.
    /// </summary>
    /// <param name="command">The batch fragmentation command containing file paths.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public async ValueTask<Unit> Handle(BatchFragmentCommand command, CancellationToken cancellationToken)
    {
        var filePaths = command.FilePaths;
        var fileCount = filePaths.TryGetNonEnumeratedCount(out var count) ? count : filePaths.Count();
        _logger.ZLogInformation($"Starting batch fragmentation for {fileCount} files.");

        var progress = command.Progress;
        var successCount = 0;
        var failureCount = 0;
        var processedCount = 0;

        // Limit concurrent file operations to prevent nested parallelism explosion
        // BatchConcurrency is tuned to avoid (N files × M chunks) resource contention
        using var semaphore = new SemaphoreSlim(ConcurrencyConfiguration.BatchConcurrency);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var tasks = filePaths.Select(async filePath =>
        {
            await semaphore.WaitAsync(linkedCts.Token).ConfigureAwait(false);
            try
            {
                var fileId = await _mediator.Send(new FragmentFileCommand(filePath), linkedCts.Token).ConfigureAwait(false);
                _logger.ZLogInformation($"Successfully processed file '{filePath}' with new FileId: {fileId}");
                Interlocked.Increment(ref successCount);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogError(ex, $"Failed to process file '{filePath}' during batch operation.");
                Interlocked.Increment(ref failureCount);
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

        _logger.ZLogInformation($"Batch fragmentation completed. Successful: {successCount}, Failed: {failureCount}");

        return Unit.Value;
    }
}