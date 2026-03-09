using DistributedFileFragmentor.Infrastructure.Services;
using FluentAssertions;
using NUnit.Framework;

namespace DistributedFileFragmentor.Infrastructure.Tests.Services;

[TestFixture]
public class AdaptiveChunkingCalculatorTests
{
    private AdaptiveChunkingCalculator _calculator;

    [SetUp]
    public void SetUp()
    {
        _calculator = new AdaptiveChunkingCalculator();
    }

    [TestCase(512 * 1024, 512 * 1024)]                        // 512KB file -> single chunk (no fragmentation)
    [TestCase(50 * 1024 * 1024, 50 * 1024 * 1024)]           // 50MB file -> single chunk (below threshold)
    [TestCase(150 * 1024 * 1024, 50 * 1024 * 1024)]          // 150MB file -> 50MB chunks
    [TestCase(500 * 1024 * 1024, 50 * 1024 * 1024)]          // 500MB file -> 50MB chunks
    [TestCase(1024L * 1024 * 1024, 100 * 1024 * 1024)]       // 1GB file -> 100MB chunks
    [TestCase(5L * 1024 * 1024 * 1024, 200 * 1024 * 1024)]   // 5GB file -> 200MB chunks
    [TestCase(20L * 1024 * 1024 * 1024, 500 * 1024 * 1024)]  // 20GB file -> 500MB chunks
    public void Calculate_Should_ReturnExpectedSize_BasedOnFileSize(long fileSize, int expectedChunkSize)
    {
        // Act
        var result = _calculator.Calculate(fileSize);

        // Assert
        result.Should().Be(expectedChunkSize);
    }
}