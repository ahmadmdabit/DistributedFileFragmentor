using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Domain.ValueObjects;
using DistributedFileFragmentor.Shared.Common.Resilience;

using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Infrastructure.Storage.Decorators;

/// <summary>
/// Decorates a storage provider with resilience patterns (retry and circuit breaker).
/// Provides fault tolerance for storage operations through exponential backoff and circuit breaking.
/// </summary>
public class ResilientStorageProvider : IStorageProvider
{
    private readonly IStorageProvider _innerProvider;
    private readonly RetryPolicy _retryPolicy;
    private readonly CircuitBreaker _circuitBreaker;

    /// <summary>
    /// Gets the provider key from the inner storage provider.
    /// </summary>
    public StorageProviderType ProviderType => _innerProvider.ProviderType;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResilientStorageProvider"/> class.
    /// </summary>
    /// <param name="innerProvider">The underlying storage provider to decorate.</param>
    /// <param name="logger">The logger for recording resilience events.</param>
    public ResilientStorageProvider(IStorageProvider innerProvider, ILogger<ResilientStorageProvider> logger)
    {
        _innerProvider = innerProvider;
        _retryPolicy = new RetryPolicy(
            maxRetries: 3,
            initialDelay: TimeSpan.FromMilliseconds(200),
            maxDelay: TimeSpan.FromSeconds(10),
            logger: logger);
        _circuitBreaker = new CircuitBreaker(
            failureThreshold: 3,
            openTimeout: TimeSpan.FromSeconds(60),
            timeProvider: TimeProvider.System,         // Or FakeTimeProvider for tests,
            logger: logger,
            onStateChange: (oldState, newState) => logger.ZLogWarning($"Circuit breaker transitioned from {oldState} to {newState}"));
    }

    /// <summary>
    /// Uploads a chunk with resilience protection (retry and circuit breaker).
    /// </summary>
    /// <param name="chunkId">The unique identifier for the chunk.</param>
    /// <param name="data">The stream containing chunk data.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The storage reference for the uploaded chunk.</returns>
    public ValueTask<StorageReference> UploadChunkAsync(Guid chunkId, Stream data, CancellationToken cancellationToken = default)
    {
        return _circuitBreaker.ExecuteAsync(ct =>
            _retryPolicy.ExecuteAsync(ct2 =>
            {
                // Reset stream position before each retry attempt
                if (data.CanSeek)
                {
                    data.Position = 0;
                }
                return _innerProvider.UploadChunkAsync(chunkId, data, ct2);
            }, ct), cancellationToken);
    }

    /// <summary>
    /// Downloads a chunk with resilience protection (retry and circuit breaker).
    /// </summary>
    /// <param name="storageReference">The storage reference for the chunk.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A stream containing the downloaded chunk data.</returns>
    public ValueTask<Stream> DownloadChunkAsync(StorageReference storageReference, CancellationToken cancellationToken = default)
    {
        return _circuitBreaker.ExecuteAsync(ct =>
            _retryPolicy.ExecuteAsync(ct2 =>
                _innerProvider.DownloadChunkAsync(storageReference, ct2), ct), cancellationToken);
    }

    /// <summary>
    /// Deletes a chunk with resilience protection (retry and circuit breaker).
    /// </summary>
    /// <param name="reference">The storage reference for the chunk.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    public async ValueTask DeleteChunkAsync(StorageReference reference, CancellationToken cancellationToken = default)
    {
        await _circuitBreaker.ExecuteAsync(ct =>
            _retryPolicy.ExecuteAsync(async ct2 =>
            {
                await _innerProvider.DeleteChunkAsync(reference, ct2);
                return Task.CompletedTask;
            }, ct), cancellationToken);
    }

    /// <summary>
    /// Retrieves storage state with resilience protection (retry and circuit breaker).
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Storage state information from the inner provider.</returns>
    public ValueTask<StorageStateInfo> GetStateAsync(CancellationToken cancellationToken = default)
    {
        return _circuitBreaker.ExecuteAsync(ct =>
            _retryPolicy.ExecuteAsync(ct2 =>
                _innerProvider.GetStateAsync(ct2), ct), cancellationToken);
    }

    /// <summary>
    /// Retrieves debug information with resilience protection (retry and circuit breaker).
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Debug information from the inner provider.</returns>
    public ValueTask<StorageDebugInfo> GetDebugInfoAsync(CancellationToken cancellationToken = default)
    {
        return _circuitBreaker.ExecuteAsync(ct =>
            _retryPolicy.ExecuteAsync(ct2 =>
                _innerProvider.GetDebugInfoAsync(ct2), ct), cancellationToken);
    }
}