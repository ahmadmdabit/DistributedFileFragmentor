using System.Runtime.CompilerServices;

using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Shared.Common.Resilience;

/// <summary>
/// <para>High-performance lock-free Circuit Breaker implementing the standard three-state pattern.</para>
/// <para>
/// State machine:
///   CLOSED ──[failures ≥ threshold]──► OPEN ──[timeout]──► HALF_OPEN
///     ▲                                                        │
///     └─────────────[probe succeeds]───────────────────────────┘
///                   [probe fails] ──► OPEN (reset timeout)
/// </para>
/// <para>
/// Design decisions:
/// - Lock-free via Interlocked/Volatile operations (no ThreadPool starvation)
/// - TimeProvider for deterministic testing
/// - HalfOpen allows exactly ONE probe request (others rejected)
/// - OperationCanceledException does NOT count as failure
/// - Custom exception type for "circuit open" rejection
/// - Sealed for JIT devirtualization
/// - No volatile keyword — all access through Volatile.Read/Interlocked APIs
/// </para>
/// </summary>
public sealed class CircuitBreaker
{
    // State constants — using int for Interlocked.CompareExchange compatibility
    private const int StateClosed = 0;

    private const int StateOpen = 1;
    private const int StateHalfOpen = 2;

    private readonly int _failureThreshold;
    private readonly TimeSpan _openTimeout;
    private readonly TimeProvider _timeProvider;
    private readonly Action<CircuitState, CircuitState>? _onStateChange;
    private readonly ILogger _logger;

    // ═══════════════════════════════════════════════════════════════
    // All mutable state — NO volatile keyword.
    // Every access goes through Volatile.Read or Interlocked.* APIs
    // which provide their own memory barriers.
    //
    // Volatile.Read  → acquire fence (reads after this see up-to-date values)
    // Interlocked.*  → full fence (both acquire + release semantics)
    // ═══════════════════════════════════════════════════════════════
    private int _state;

    private long _failureCount;
    private long _lastFailureTimestamp;
    private long _lastStateChangeTimestamp;

    // Metrics
    private long _totalExecutions;

    private long _totalSuccesses;
    private long _totalFailures;
    private long _totalRejections;

    // HalfOpen probe gate — 0 = no probe, 1 = probe in progress
    private int _halfOpenProbeActive;

    /// <summary>
    /// Defines the possible states of the circuit breaker.
    /// </summary>
    public enum CircuitState
    {
        /// <summary>Circuit is closed; requests pass through normally.</summary>
        Closed = StateClosed,

        /// <summary>Circuit is open; requests are rejected immediately.</summary>
        Open = StateOpen,

        /// <summary>Circuit is half-open; a single probe request is allowed.</summary>
        HalfOpen = StateHalfOpen
    }

    /// <summary>
    /// Snapshot of circuit breaker metrics. Immutable record for thread-safe reading.
    /// </summary>
    public readonly record struct CircuitBreakerMetrics(
        CircuitState State,
        long TotalExecutions,
        long TotalSuccesses,
        long TotalFailures,
        long TotalRejections,
        int CurrentFailureCount,
        DateTimeOffset LastStateChange);

    /// <summary>
    /// Initializes a new circuit breaker instance.
    /// </summary>
    /// <param name="failureThreshold">
    /// Number of consecutive failures before opening the circuit.
    /// Must be greater than zero.
    /// </param>
    /// <param name="openTimeout">
    /// Duration the circuit remains open before allowing a probe request.
    /// Defaults to 30 seconds.
    /// </param>
    /// <param name="timeProvider">
    /// Time provider for deterministic testing. Defaults to <see cref="TimeProvider.System"/>.
    /// </param>
    /// <param name="onStateChange">
    /// Optional callback invoked on state transitions. Receives (oldState, newState).
    /// Must be non-blocking — invoked inline during state transition.
    /// </param>
    public CircuitBreaker(
        int failureThreshold = 3,
        TimeSpan? openTimeout = null,
        TimeProvider? timeProvider = null,
        ILogger? logger = null,
        Action<CircuitState, CircuitState>? onStateChange = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(failureThreshold, 1);

        if (openTimeout.HasValue)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(
                openTimeout.Value, TimeSpan.Zero);
        }

        _failureThreshold = failureThreshold;
        _openTimeout = openTimeout ?? TimeSpan.FromSeconds(30);
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        _onStateChange = onStateChange;

        _state = StateClosed;
        _lastStateChangeTimestamp = _timeProvider.GetUtcNow().Ticks;
    }

    /// <summary>Current circuit state (thread-safe read with acquire semantics).</summary>
    public CircuitState CurrentState => (CircuitState)Volatile.Read(ref _state);

    /// <summary>Last state transition timestamp.</summary>
    public DateTimeOffset LastStateChange =>
        new(Interlocked.Read(ref _lastStateChangeTimestamp), TimeSpan.Zero);

    /// <summary>
    /// Returns a consistent snapshot of all metrics.
    /// Values are individually atomic but the snapshot is NOT a global transaction —
    /// acceptable for monitoring/diagnostics.
    /// </summary>
    public CircuitBreakerMetrics GetMetrics() => new(
        State: CurrentState,
        TotalExecutions: Interlocked.Read(ref _totalExecutions),
        TotalSuccesses: Interlocked.Read(ref _totalSuccesses),
        TotalFailures: Interlocked.Read(ref _totalFailures),
        TotalRejections: Interlocked.Read(ref _totalRejections),
        CurrentFailureCount: (int)Interlocked.Read(ref _failureCount),
        LastStateChange: LastStateChange);

    /// <summary>
    /// Executes an asynchronous operation with circuit breaker protection.
    /// </summary>
    /// <typeparam name="T">Return type of the operation.</typeparam>
    /// <param name="action">The operation to execute.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The operation result.</returns>
    /// <exception cref="CircuitBreakerOpenException">
    /// Thrown when the circuit is open and the request is rejected.
    /// </exception>
    public async ValueTask<T> ExecuteAsync<T>(
        Func<CancellationToken, ValueTask<T>> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        var probeAttempt = EvaluateState();

        Interlocked.Increment(ref _totalExecutions);

        try
        {
            var result = await action(cancellationToken).ConfigureAwait(false);
            OnSuccess(probeAttempt);
            return result;
        }
        catch (OperationCanceledException)
        {
            // Cancellation is NOT a service failure — do not count against threshold.
            // If this was a probe, release the probe gate without state change.
            if (probeAttempt)
            {
                ReleaseProbeGate();
            }

            throw;
        }
        catch
        {
            OnFailure(probeAttempt);
            throw;
        }
    }

    /// <summary>
    /// Executes an asynchronous operation (no return value) with circuit breaker protection.
    /// </summary>
    public async ValueTask ExecuteAsync(
        Func<CancellationToken, ValueTask> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        var probeAttempt = EvaluateState();

        Interlocked.Increment(ref _totalExecutions);

        try
        {
            await action(cancellationToken).ConfigureAwait(false);
            OnSuccess(probeAttempt);
        }
        catch (OperationCanceledException)
        {
            if (probeAttempt)
            {
                ReleaseProbeGate();
            }

            throw;
        }
        catch
        {
            OnFailure(probeAttempt);
            throw;
        }
    }

    /// <summary>
    /// Manually resets the circuit breaker to the Closed state.
    /// Useful for administrative recovery or testing.
    /// </summary>
    public void ManualReset()
    {
        TransitionTo(StateClosed);
        Interlocked.Exchange(ref _failureCount, 0);
        Interlocked.Exchange(ref _halfOpenProbeActive, 0);
    }

    /// <summary>
    /// <para>
    /// Evaluates the current state and determines whether the request should proceed.
    /// Returns true if this request is a HalfOpen probe attempt.
    /// </para>
    /// <para>
    /// State transitions:
    ///   CLOSED    → Allow (return false)
    ///   OPEN      → Check timeout
    ///               → Expired: Transition to HALF_OPEN, try acquire probe (return true)
    ///               → Not expired: Reject (throw)
    ///   HALF_OPEN → If no active probe: acquire probe gate (return true)
    ///             → If probe active: Reject (throw)
    /// </para>
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool EvaluateState()
    {
        var currentState = Volatile.Read(ref _state);

        // CLOSED — fast path (expected common case, no memory barriers beyond the read)
        if (currentState == StateClosed)
            return false;

        // OPEN — check if timeout has elapsed
        if (currentState == StateOpen)
        {
            var lastFailureTicks = Interlocked.Read(ref _lastFailureTimestamp);
            var elapsed = _timeProvider.GetUtcNow() -
                          new DateTimeOffset(lastFailureTicks, TimeSpan.Zero);

            if (elapsed <= _openTimeout)
            {
                Interlocked.Increment(ref _totalRejections);

                _logger.ZLogWarning($"Circuit breaker rejected request. State: Open. Retry after: {(_openTimeout - elapsed).TotalSeconds:F1}s.");

                throw new CircuitBreakerOpenException(_openTimeout - elapsed);
            }

            // Timeout expired — try to transition to HalfOpen
            if (Interlocked.CompareExchange(ref _state, StateHalfOpen, StateOpen) == StateOpen)
            {
                Interlocked.Exchange(
                    ref _lastStateChangeTimestamp,
                    _timeProvider.GetUtcNow().Ticks);

                _onStateChange?.Invoke(CircuitState.Open, CircuitState.HalfOpen);
            }

            // Fall through to HalfOpen probe acquisition
        }

        // HALF_OPEN — try to acquire the probe gate
        if (Interlocked.CompareExchange(ref _halfOpenProbeActive, 1, 0) == 0)
        {
            return true;
        }

        // Another probe already in progress — reject
        Interlocked.Increment(ref _totalRejections);

        _logger.ZLogWarning($"Circuit breaker rejected request. State: HalfOpen. Probe already in progress.");

        throw new CircuitBreakerOpenException(
            TimeSpan.Zero,
            "Circuit is half-open and a probe request is already in progress.");
    }

    /// <summary>
    /// Called when the operation succeeds.
    /// Resets failure count. If this was a probe, transitions to Closed.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void OnSuccess(bool wasProbe)
    {
        Interlocked.Increment(ref _totalSuccesses);

        if (wasProbe)
        {
            _logger.ZLogInformation($"Circuit breaker probe succeeded. Recovering to Closed state.");

            Interlocked.Exchange(ref _failureCount, 0);
            Interlocked.Exchange(ref _halfOpenProbeActive, 0);
            TransitionTo(StateClosed);
        }
        else
        {
            Interlocked.Exchange(ref _failureCount, 0);
        }
    }

    /// <summary>
    /// Called when the operation fails (excludes OperationCanceledException).
    /// Increments failure count. Opens circuit if threshold reached or probe failed.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void OnFailure(bool wasProbe)
    {
        Interlocked.Increment(ref _totalFailures);
        Interlocked.Exchange(ref _lastFailureTimestamp, _timeProvider.GetUtcNow().Ticks);

        if (wasProbe)
        {
            _logger.ZLogWarning($"Circuit breaker probe failed. Returning to Open state.");

            Interlocked.Exchange(ref _halfOpenProbeActive, 0);
            TransitionTo(StateOpen);
            return;
        }

        var newCount = Interlocked.Increment(ref _failureCount);

        _logger.ZLogWarning($"Circuit breaker failure recorded. Count: {newCount}/{_failureThreshold}.");

        if (newCount >= _failureThreshold)
        {
            TransitionTo(StateOpen);
        }
    }

    /// <summary>
    /// Releases the HalfOpen probe gate without changing state.
    /// Used when the probe is cancelled (not failure, not success).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ReleaseProbeGate()
    {
        Interlocked.Exchange(ref _halfOpenProbeActive, 0);
    }

    /// <summary>
    /// Atomically transitions to the target state.
    /// Invokes the state change callback if the state actually changed.
    /// </summary>
    private void TransitionTo(int targetState)
    {
        var previousState = Interlocked.Exchange(ref _state, targetState);

        if (previousState != targetState)
        {
            Interlocked.Exchange(
                ref _lastStateChangeTimestamp,
                _timeProvider.GetUtcNow().Ticks);

            _logger.ZLogWarning($"Circuit breaker state transition: {(CircuitState)previousState} → {(CircuitState)targetState}.");

            _onStateChange?.Invoke((CircuitState)previousState, (CircuitState)targetState);
        }
    }
}

/// <summary>
/// <para>
/// Thrown when the circuit breaker rejects a request because the circuit is open.
/// Provides <see cref="RetryAfter"/> for callers to implement backoff strategies.
/// </para>
/// <para>
/// Usage:
///   try { await breaker.ExecuteAsync(...); }
///   catch (CircuitBreakerOpenException ex)
///   {
///       Response.Headers.RetryAfter = ex.RetryAfter.TotalSeconds.ToString("F0");
///       return StatusCode(503);
///   }
/// </para>
/// </summary>
public sealed class CircuitBreakerOpenException : Exception
{
    private const string DefaultMessage = "Circuit breaker is open and cannot execute the request.";

    /// <summary>
    /// Estimated time remaining before the circuit transitions to half-open.
    /// <see cref="TimeSpan.Zero"/> if unknown or if a probe is already in progress.
    /// </summary>
    public TimeSpan RetryAfter { get; }

    /// <summary>
    /// Initializes with default message and no retry information.
    /// </summary>
    public CircuitBreakerOpenException()
        : base(DefaultMessage)
    {
        RetryAfter = TimeSpan.Zero;
    }

    /// <summary>
    /// Initializes with a custom message.
    /// </summary>
    public CircuitBreakerOpenException(string message)
        : base(message)
    {
        RetryAfter = TimeSpan.Zero;
    }

    /// <summary>
    /// Initializes with a custom message and inner exception.
    /// </summary>
    public CircuitBreakerOpenException(string message, Exception innerException)
        : base(message, innerException)
    {
        RetryAfter = TimeSpan.Zero;
    }

    /// <summary>
    /// Initializes with the estimated time before the circuit allows a probe request.
    /// </summary>
    /// <param name="retryAfter">Time remaining before half-open transition.</param>
    public CircuitBreakerOpenException(TimeSpan retryAfter)
        : base($"Circuit breaker is open. Retry after {retryAfter.TotalSeconds:F1} seconds.")
    {
        RetryAfter = retryAfter;
    }

    /// <summary>
    /// Initializes with retry information and a custom message.
    /// </summary>
    /// <param name="retryAfter">Time remaining before half-open transition.</param>
    /// <param name="message">Custom exception message.</param>
    public CircuitBreakerOpenException(TimeSpan retryAfter, string message)
        : base(message)
    {
        RetryAfter = retryAfter;
    }

    /// <summary>
    /// Initializes with retry information, a custom message, and inner exception.
    /// </summary>
    /// <param name="retryAfter">Time remaining before half-open transition.</param>
    /// <param name="message">Custom exception message.</param>
    /// <param name="innerException">The exception that caused this rejection.</param>
    public CircuitBreakerOpenException(TimeSpan retryAfter, string message, Exception innerException)
        : base(message, innerException)
    {
        RetryAfter = retryAfter;
    }
}