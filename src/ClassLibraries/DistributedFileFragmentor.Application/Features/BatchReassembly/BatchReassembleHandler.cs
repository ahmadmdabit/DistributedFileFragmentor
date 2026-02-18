using DistributedFileFragmentor.Application.Features.Reassembly;
using DistributedFileFragmentor.Shared.Common;

using Mediator;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Features.BatchReassembly;

/// <summary>
/// Handles batch reassembly of multiple fragmented files.
/// Processes each file in parallel with isolated scopes to prevent DbContext concurrency issues.
/// </summary>
public sealed class BatchReassembleHandler : ICommandHandler<BatchReassembleCommand>
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BatchReassembleHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="BatchReassembleHandler"/> class.
    /// </summary>
    /// <param name="scopeFactory">Factory for creating service scopes for parallel operations.</param>
    /// <param name="logger">The logger for recording batch operation events.</param>
    public BatchReassembleHandler(IServiceScopeFactory scopeFactory, ILogger<BatchReassembleHandler> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Handles the batch reassembly command.
    /// Processes multiple files in parallel with concurrency limited by semaphore.
    /// </summary>
    /// <param name="command">The batch reassembly command containing file IDs and output paths.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public async ValueTask<Unit> Handle(BatchReassembleCommand command, CancellationToken cancellationToken)
    {
        var reassemblyRequests = command.ReassemblyRequests;
        var fileCount = reassemblyRequests.TryGetNonEnumeratedCount(out var count) ? count : reassemblyRequests.Count();
        _logger.ZLogInformation($"Starting batch reassembly for {fileCount} files.");

        var progress = command.Progress;
        var successCount = 0;
        var failureCount = 0;
        var processedCount = 0;

        // Limit concurrent file operations to prevent nested parallelism explosion
        // BatchConcurrency is tuned to avoid (N files × M chunks) resource contention
        using var semaphore = new SemaphoreSlim(ConcurrencyConfiguration.BatchConcurrency);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var tasks = reassemblyRequests.Select(async request =>
        {
            await semaphore.WaitAsync(linkedCts.Token).ConfigureAwait(false);
            try
            {
                // Create isolated scope for each parallel operation to prevent DbContext sharing
                await using var scope = _scopeFactory.CreateAsyncScope();
                var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
                
                await mediator.Send(new ReassembleFileCommand(request.FileId, request.OutputPath), linkedCts.Token).ConfigureAwait(false);
                _logger.ZLogInformation($"Successfully reassembled file '{request.FileId}' to '{request.OutputPath}'");
                Interlocked.Increment(ref successCount);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.ZLogError(ex, $"Failed to reassemble file '{request.FileId}' during batch operation.");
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

        _logger.ZLogInformation($"Batch reassembly completed. Successful: {successCount}, Failed: {failureCount}");

        return Unit.Value;
    }
}