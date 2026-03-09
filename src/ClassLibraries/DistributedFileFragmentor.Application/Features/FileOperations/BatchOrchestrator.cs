using System.Collections.Concurrent;

using Microsoft.Extensions.DependencyInjection;

namespace DistributedFileFragmentor.Application.Features.FileOperations;

/// <summary>
/// Orchestrates batch processing of file operations with concurrency control and error aggregation.
/// Eliminates boilerplate duplication across handlers.
/// </summary>
internal static class BatchOrchestrator
{
    /// <summary>
    /// Executes an operation on multiple inputs in parallel with scope isolation.
    /// </summary>
    /// <typeparam name="TInput">Type of input items.</typeparam>
    /// <typeparam name="TSuccess">Type of successful results.</typeparam>
    /// <typeparam name="TFailure">Type of failure results.</typeparam>
    /// <param name="inputs">Collection of inputs to process.</param>
    /// <param name="scopeFactory">Service scope factory for isolation.</param>
    /// <param name="execute">Async operation to execute per input.</param>
    /// <param name="onFailure">Function to convert exception to failure result.</param>
    /// <param name="concurrency">Maximum concurrent operations.</param>
    /// <param name="progress">Optional progress reporter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Tuple of successful and failed results.</returns>
    public static async ValueTask<(ConcurrentBag<TSuccess> Successful, ConcurrentBag<TFailure> Failed)>
        ExecuteAsync<TInput, TSuccess, TFailure>(
            IReadOnlyList<TInput> inputs,
            IServiceScopeFactory scopeFactory,
            Func<IServiceProvider, TInput, CancellationToken, ValueTask<TSuccess>> execute,
            Func<TInput, Exception, TFailure> onFailure,
            int concurrency,
            IProgress<int>? progress,
            CancellationToken cancellationToken)
    {
        var successful = new ConcurrentBag<TSuccess>();
        var failed = new ConcurrentBag<TFailure>();
        var processedCount = 0;

        using var semaphore = new SemaphoreSlim(concurrency);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var tasks = inputs.Select(async input =>
        {
            await semaphore.WaitAsync(linkedCts.Token).ConfigureAwait(false);
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                successful.Add(await execute(scope.ServiceProvider, input, linkedCts.Token).ConfigureAwait(false));
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { failed.Add(onFailure(input, ex)); }
            finally
            {
                semaphore.Release();
                progress?.Report(Interlocked.Increment(ref processedCount));
            }
        });

        try { await Task.WhenAll(tasks).ConfigureAwait(false); }
        catch (OperationCanceledException) { await linkedCts.CancelAsync().ConfigureAwait(false); throw; }

        return (successful, failed);
    }
}