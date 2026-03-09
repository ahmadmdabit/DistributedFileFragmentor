using DistributedFileFragmentor.Shared.Common.Resilience;

using FluentAssertions;
using NUnit.Framework;

namespace DistributedFileFragmentor.Infrastructure.Tests.Resilience;

[TestFixture]
public class CircuitBreakerTests
{
    [Test]
    public async Task ExecuteAsync_ShouldThrowCircuitBreakerOpenException_WhenCircuitIsOpenAndTimeoutNotReached()
    {
        // Arrange
        var cb = new CircuitBreaker(failureThreshold: 1, openTimeout: TimeSpan.FromMinutes(1));

        // 1. Trigger a failure to move state from Closed -> Open
        Func<CancellationToken, ValueTask<string>> failingAction = ct => throw new Exception("Initial Failure");
        try
        {
            await cb.ExecuteAsync(failingAction, CancellationToken.None);
        }
        catch (Exception)
        {
            // Expected
        }

        // Act & Assert
        Func<CancellationToken, ValueTask<string>> act = ct => ValueTask.FromResult("Should not run");
        try
        {
            await cb.ExecuteAsync(act, CancellationToken.None);
            Assert.Fail("Should have thrown CircuitBreakerOpenException");
        }
        catch (CircuitBreakerOpenException ex)
        {
            ex.Message.Should().Contain("Circuit breaker is open");
        }
    }

    [Test]
    public async Task ExecuteAsync_ShouldTransitionToHalfOpen_WhenCircuitIsOpenAndTimeoutHasPassed()
    {
        // Arrange
        var timeout = TimeSpan.FromMilliseconds(100);
        var cb = new CircuitBreaker(failureThreshold: 1, openTimeout: timeout);

        // 1. Trigger a failure to move state to Open
        Func<CancellationToken, ValueTask<string>> failingAction = ct => throw new Exception("Initial Failure");
        try
        {
            await cb.ExecuteAsync(failingAction, CancellationToken.None);
        }
        catch (Exception)
        {
            // Expected
        }

        // 2. Wait for the timeout to expire
        await Task.Delay(timeout.Add(TimeSpan.FromMilliseconds(50)));

        // Act
        var result = await cb.ExecuteAsync(ct => ValueTask.FromResult("Recovered"), CancellationToken.None);

        // Assert
        result.Should().Be("Recovered");
    }
}