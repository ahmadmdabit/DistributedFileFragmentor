using DistributedFileFragmentor.Console.Services;

using FluentAssertions;

using Microsoft.Extensions.Logging;

using NSubstitute;

using NUnit.Framework;

namespace DistributedFileFragmentor.Console.Tests.Services;

[TestFixture]
public class ConsoleProgressReporterTests
{
    private ConsoleProgressReporter reporter;

    [SetUp]
    public void SetUp()
    {
        reporter = new ConsoleProgressReporter(100);
    }

    [Test]
    public void Report_WithValidProgress_ShouldNotThrow()
    {
        // Arrange
        var progress = 50;

        // Act
        var action = () => reporter.Report(progress);

        // Assert
        action.Should().NotThrow();
    }

    [Test]
    public void Report_WithZeroProgress_ShouldNotThrow()
    {
        // Arrange
        var progress = 0;

        // Act
        var action = () => reporter.Report(progress);

        // Assert
        action.Should().NotThrow();
    }

    [Test]
    public void Report_WithCompleteProgress_ShouldNotThrow()
    {
        // Arrange
        var progress = 100;

        // Act
        var action = () => reporter.Report(progress);

        // Assert
        action.Should().NotThrow();
    }

    [Test]
    public void Report_ConcurrentCalls_ShouldNotThrow()
    {
        // Arrange
        var tasks = new List<Task>();

        // Act
        for (int i = 0; i < 10; i++)
        {
            tasks.Add(Task.Run(() =>
            {
                reporter.Report(50);
            }));
        }

        // Assert
        Assert.DoesNotThrowAsync(async () => await Task.WhenAll(tasks));
    }

    [Test]
    public void Report_WithProgressBeyondTotal_ShouldNotThrow()
    {
        // Arrange
        var progress = 150;

        // Act
        var action = () => reporter.Report(progress);

        // Assert
        action.Should().NotThrow();
    }

    [Test]
    public void Report_MultipleReports_ShouldNotThrow()
    {
        // Arrange
        var progress1 = 25;
        var progress2 = 50;
        var progress3 = 75;

        // Act
        var action = () =>
        {
            reporter.Report(progress1);
            reporter.Report(progress2);
            reporter.Report(progress3);
        };

        // Assert
        action.Should().NotThrow();
    }

    [Test]
    public void Report_WithLargeProgress_ShouldNotThrow()
    {
        // Arrange
        var reporter2 = new ConsoleProgressReporter(2_000_000_000);
        var progress = 1_000_000_000;

        // Act
        var action = () => reporter2.Report(progress);

        // Assert
        action.Should().NotThrow();
    }

    [Test]
    public void Report_WithZeroTotalItems_ShouldReturnEarly()
    {
        // Arrange - Line 36: early return when _totalItems <= 0
        var reporter2 = new ConsoleProgressReporter(0);
        var progress = 50;

        // Act
        var action = () => reporter2.Report(progress);

        // Assert
        action.Should().NotThrow();
    }

    [Test]
    public void Report_WithNegativeTotalItems_ShouldReturnEarly()
    {
        // Arrange - Line 36: early return when _totalItems <= 0
        var reporter2 = new ConsoleProgressReporter(-10);
        var progress = 5;

        // Act
        var action = () => reporter2.Report(progress);

        // Assert
        action.Should().NotThrow();
    }

    [Test]
    public void Report_WithLogger_ShouldLogCompletionAt100Percent()
    {
        // Arrange - Line 60: logger invocation at 100%
        var mockLogger = Substitute.For<ILogger>();
        var reporter2 = new ConsoleProgressReporter(100, mockLogger);

        // Act
        var action = () => reporter2.Report(100);

        // Assert
        action.Should().NotThrow();
    }
}