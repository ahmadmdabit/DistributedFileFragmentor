using System.Runtime.CompilerServices;

using DistributedFileFragmentor.Shared.Common.Logging;

using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Shared.Common.Resilience;

/// <summary>
/// <para>High-performance exponential backoff retry policy with jitter.</para>
/// <para>
/// Features:
/// - Exponential backoff with decorrelated jitter (prevents thundering herd)
/// - Exception filtering (only retry transient failures)
/// - OperationCanceledException always propagates immediately
/// - TimeProvider for deterministic testing
/// - Sealed for JIT devirtualization
/// - Zero unnecessary allocations on success path
/// </para>
/// <para>Delay formula: delay = min(maxDelay, initialDelay × 2^attempt × (0.75 + random(0..0.5)))</para>
/// </summary>
public sealed class RetryPolicy
{
    private readonly int _maxRetries;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _maxDelay;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly Func<Exception, bool>? _shouldRetry;

    /// <summary>
    /// Initializes a new retry policy instance.
    /// </summary>
    /// <param name="maxRetries">
    /// Maximum number of retry attempts (not including the initial attempt).
    /// Must be greater than zero.
    /// </param>
    /// <param name="initialDelay">
    /// Base delay before the first retry. Subsequent delays grow exponentially.
    /// Defaults to 1 second.
    /// </param>
    /// <param name="maxDelay">
    /// Maximum delay cap to prevent unbounded growth.
    /// Defaults to 30 seconds.
    /// </param>
    /// <param name="timeProvider">
    /// Time provider for deterministic testing. Defaults to <see cref="TimeProvider.System"/>.
    /// </param>
    /// <param name="logger">
    /// Logger for retry events. Defaults to <see cref="Microsoft.Extensions.Logging.Abstractions.NullLogger"/>.
    /// </param>
    /// <param name="shouldRetry">
    /// Optional predicate to filter which exceptions are retryable.
    /// Returns true if the exception should trigger a retry, false to propagate immediately.
    /// Defaults to retrying all exceptions (except <see cref="OperationCanceledException"/>
    /// which is always propagated).
    /// </param>
    public RetryPolicy(
        int maxRetries = 3,
        TimeSpan? initialDelay = null,
        TimeSpan? maxDelay = null,
        TimeProvider? timeProvider = null,
        ILogger? logger = null,
        Func<Exception, bool>? shouldRetry = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRetries, 1);

        if (initialDelay.HasValue)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(
                initialDelay.Value, TimeSpan.Zero);
        }

        if (maxDelay.HasValue)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(
                maxDelay.Value, TimeSpan.Zero);
        }

        _maxRetries = maxRetries;
        _initialDelay = initialDelay ?? TimeSpan.FromSeconds(1);
        _maxDelay = maxDelay ?? TimeSpan.FromSeconds(30);
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger ?? NullLoggerFactory.Create();
        _shouldRetry = shouldRetry;
    }

    /// <summary>
    /// Executes an asynchronous operation with exponential backoff retry logic.
    /// </summary>
    /// <typeparam name="T">The return type of the operation.</typeparam>
    /// <param name="action">The asynchronous operation to execute.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The operation result if successful.</returns>
    /// <exception cref="RetryExhaustedException">Thrown when all retry attempts are exhausted.</exception>
    /// <exception cref="OperationCanceledException">Thrown immediately on cancellation (never retried).</exception>
    public async ValueTask<T> ExecuteAsync<T>(
        Func<CancellationToken, ValueTask<T>> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        // First attempt — no delay, no exception list allocation
        try
        {
            return await action(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw; // Never retry cancellation
        }
        catch (Exception ex) when (IsRetryable(ex))
        {
            // First attempt failed — enter retry loop
            // Only allocate exception list when we actually need retries
            return await ExecuteWithRetriesAsync(action, ex, cancellationToken)
                .ConfigureAwait(false);
        }
        // Non-retryable exceptions propagate naturally (no catch)
    }

    /// <summary>
    /// Executes an asynchronous operation (no return value) with exponential backoff retry logic.
    /// </summary>
    public async ValueTask ExecuteAsync(
        Func<CancellationToken, ValueTask> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        try
        {
            await action(cancellationToken).ConfigureAwait(false);
            return;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (IsRetryable(ex))
        {
            await ExecuteWithRetriesAsync(action, ex, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Retry loop for value-returning operations.
    /// Separated from the first attempt to keep the success path allocation-free.
    /// </summary>
    private async ValueTask<T> ExecuteWithRetriesAsync<T>(
        Func<CancellationToken, ValueTask<T>> action,
        Exception firstException,
        CancellationToken cancellationToken)
    {
        // Stack-allocate is not possible across await — use List
        // Only allocated when retries are actually needed (failure path)
        var exceptions = new List<Exception>(_maxRetries + 1) { firstException };

        LogRetryAttempt(firstException, 1);

        for (var attempt = 1; attempt <= _maxRetries; attempt++)
        {
            await DelayWithJitterAsync(attempt - 1, cancellationToken)
                .ConfigureAwait(false);

            try
            {
                return await action(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw; // Never retry cancellation — even mid-retry
            }
            catch (Exception ex) when (IsRetryable(ex))
            {
                exceptions.Add(ex);

                if (attempt < _maxRetries)
                {
                    LogRetryAttempt(ex, attempt + 1);
                }
            }
            // Non-retryable exceptions propagate naturally
        }

        // All retries exhausted
        var lastException = exceptions[^1];

        _logger.ZLogError(lastException, $"All {_maxRetries} retry attempts exhausted. Total failures: {exceptions.Count}.");

        throw new RetryExhaustedException(
            _maxRetries,
            exceptions,
            lastException);
    }

    /// <summary>
    /// Retry loop for void-returning operations.
    /// </summary>
    private async ValueTask ExecuteWithRetriesAsync(
        Func<CancellationToken, ValueTask> action,
        Exception firstException,
        CancellationToken cancellationToken)
    {
        var exceptions = new List<Exception>(_maxRetries + 1) { firstException };

        LogRetryAttempt(firstException, 1);

        for (var attempt = 1; attempt <= _maxRetries; attempt++)
        {
            await DelayWithJitterAsync(attempt - 1, cancellationToken)
                .ConfigureAwait(false);

            try
            {
                await action(cancellationToken).ConfigureAwait(false);
                return; // Success
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (IsRetryable(ex))
            {
                exceptions.Add(ex);

                if (attempt < _maxRetries)
                {
                    LogRetryAttempt(ex, attempt + 1);
                }
            }
        }

        var lastException = exceptions[^1];

        _logger.ZLogError(lastException, $"All {_maxRetries} retry attempts exhausted. Total failures: {exceptions.Count}.");

        throw new RetryExhaustedException(
            _maxRetries,
            exceptions,
            lastException);
    }

    /// <summary>
    /// <para>Computes exponential backoff delay with decorrelated jitter.</para>
    /// <para>
    /// Jitter prevents the "thundering herd" problem where multiple clients
    /// retry at exactly the same intervals, causing synchronized load spikes.
    /// </para>
    /// <para>
    /// Formula: delay = min(maxDelay, initialDelay × 2^attempt × jitter)
    /// Where jitter is uniformly distributed in [0.75, 1.25]
    /// </para>
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private async ValueTask DelayWithJitterAsync(
        int attempt,
        CancellationToken cancellationToken)
    {
        // Exponential base: initialDelay × 2^attempt
        var exponentialMs = _initialDelay.TotalMilliseconds * Math.Pow(2, attempt);

        // Decorrelated jitter: ±25% randomization
        // Uses Random.Shared (thread-safe in .NET 6+)
        var jitter = 0.75 + (Random.Shared.NextDouble() * 0.5); // [0.75, 1.25]
        var delayMs = exponentialMs * jitter;

        // Cap at maximum delay
        var finalDelay = TimeSpan.FromMilliseconds(
            Math.Min(delayMs, _maxDelay.TotalMilliseconds));

        _logger.ZLogDebug($"Retry delay: {finalDelay.TotalMilliseconds:F0}ms (base: {exponentialMs:F0}ms, jitter: {jitter:F2}).");

        await Task.Delay(finalDelay, _timeProvider, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Determines whether the exception should trigger a retry.
    /// OperationCanceledException is handled separately (always propagates).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsRetryable(Exception ex)
    {
        return _shouldRetry?.Invoke(ex) ?? true;
    }

    /// <summary>
    /// Logs a retry attempt with structured logging.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void LogRetryAttempt(Exception ex, int attemptNumber)
    {
        _logger.ZLogWarning(ex, $"Operation failed on attempt {attemptNumber}/{(_maxRetries + 1)}. Retrying..."); // +1 because maxRetries doesn't include the initial attempt
    }
}

/// <summary>
/// <para>Thrown when all retry attempts are exhausted.</para>
/// <para>
/// Provides access to all individual attempt exceptions and uses the
/// LAST exception as the inner exception (most recent failure is typically
/// most relevant for diagnostics).
/// </para>
/// <para>
/// Replaces AggregateException which has ambiguous semantics
/// (parallel failures vs sequential retries) and forces callers
/// to unwrap unnecessarily.
/// </para>
/// </summary>
public sealed class RetryExhaustedException : Exception
{
    /// <summary>
    /// Number of retry attempts that were made (not including the initial attempt).
    /// </summary>
    public int AttemptsExhausted { get; }

    /// <summary>
    /// All exceptions from each failed attempt, in chronological order.
    /// </summary>
    public IReadOnlyList<Exception> AttemptExceptions { get; }

    public RetryExhaustedException()
        : base("All retry attempts exhausted.")
    {
        AttemptsExhausted = 0;
        AttemptExceptions = [];
    }

    public RetryExhaustedException(string message)
        : base(message)
    {
        AttemptsExhausted = 0;
        AttemptExceptions = [];
    }

    public RetryExhaustedException(string message, Exception innerException)
        : base(message, innerException)
    {
        AttemptsExhausted = 0;
        AttemptExceptions = [];
    }

    public RetryExhaustedException(
        int attemptsExhausted,
        IReadOnlyList<Exception> attemptExceptions,
        Exception lastException)
        : base(
            $"Operation failed after {attemptsExhausted} retry attempts " +
            $"({attemptExceptions.Count} total failures).",
            lastException)
    {
        AttemptsExhausted = attemptsExhausted;
        AttemptExceptions = attemptExceptions;
    }
}