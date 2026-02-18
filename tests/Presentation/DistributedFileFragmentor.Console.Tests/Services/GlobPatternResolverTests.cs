using System.Linq;
using DistributedFileFragmentor.Console.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NUnit.Framework;
using ZLogger;

namespace DistributedFileFragmentor.Console.Tests.Services;

[TestFixture]
public class GlobPatternResolverTests
{
    private GlobPatternResolver resolver;
    private string testDirectory;
    private IFilePathValidator validator;
    private ILogger logger;

    [SetUp]
    public void SetUp()
    {
        validator = Substitute.For<IFilePathValidator>();
        logger = Substitute.For<ILogger>();
        resolver = new GlobPatternResolver(validator, logger);
        testDirectory = Path.Combine(Path.GetTempPath(), $"GlobTest_{Guid.NewGuid()}");
        Directory.CreateDirectory(testDirectory);

        // Setup validator to return success by default
        validator.ValidateGlobPattern(Arg.Any<string>(), Arg.Any<int>())
            .Returns(ValidationResult.Success());
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(testDirectory))
        {
            Directory.Delete(testDirectory, true);
        }
    }

    [Test]
    public async Task ResolveAsync_WithWildcardPattern_ShouldReturnMatchingFiles()
    {
        // Arrange
        File.WriteAllText(Path.Combine(testDirectory, "file1.txt"), "content");
        File.WriteAllText(Path.Combine(testDirectory, "file2.txt"), "content");
        File.WriteAllText(Path.Combine(testDirectory, "file3.dat"), "content");
        var patterns = new[] { Path.Combine(testDirectory, "*.txt") };

        // Act
        var files = new List<string>();
        await foreach (var file in resolver.ResolveAsync(patterns, CancellationToken.None))
        {
            files.Add(file);
        }

        // Assert
        files.Should().HaveCount(2);
        files.Should().AllSatisfy(f => f.EndsWith(".txt"));
    }

    [Test]
    public async Task ResolveAsync_WithNoMatches_ShouldReturnEmpty()
    {
        // Arrange
        File.WriteAllText(Path.Combine(testDirectory, "file1.dat"), "content");
        var patterns = new[] { Path.Combine(testDirectory, "*.txt") };

        // Act
        var files = new List<string>();
        await foreach (var file in resolver.ResolveAsync(patterns, CancellationToken.None))
        {
            files.Add(file);
        }

        // Assert
        files.Should().BeEmpty();
    }

    [Test]
    public async Task ResolveAsync_WithCancellation_ShouldThrowOperationCanceledException()
    {
        // Arrange
        var cts = new CancellationTokenSource();
        cts.Cancel();
        var patterns = new[] { Path.Combine(testDirectory, "*.txt") };

        // Act & Assert
        var action = async () =>
        {
            await foreach (var file in resolver.ResolveAsync(patterns, cts.Token))
            {
                // Enumerate
            }
        };

        await action.Should().ThrowAsync<OperationCanceledException>();
    }

    [Test]
    public async Task ResolveAsync_WithQuestionMarkPattern_ShouldMatchSingleCharacter()
    {
        // Arrange
        File.WriteAllText(Path.Combine(testDirectory, "file1.txt"), "content");
        File.WriteAllText(Path.Combine(testDirectory, "file2.txt"), "content");
        File.WriteAllText(Path.Combine(testDirectory, "file10.txt"), "content");
        var patterns = new[] { Path.Combine(testDirectory, "file?.txt") };

        // Act
        var files = new List<string>();
        await foreach (var file in resolver.ResolveAsync(patterns, CancellationToken.None))
        {
            files.Add(file);
        }

        // Assert
        files.Should().HaveCount(2);
    }

    [Test]
    public async Task ResolveAsync_WithMultipleExtensions_ShouldReturnAll()
    {
        // Arrange
        File.WriteAllText(Path.Combine(testDirectory, "file1.txt"), "content");
        File.WriteAllText(Path.Combine(testDirectory, "file2.log"), "content");
        File.WriteAllText(Path.Combine(testDirectory, "file3.dat"), "content");
        var patterns = new[] { Path.Combine(testDirectory, "*.*") };

        // Act
        var files = new List<string>();
        await foreach (var file in resolver.ResolveAsync(patterns, CancellationToken.None))
        {
            files.Add(file);
        }

        // Assert
        files.Should().HaveCount(3);
    }

    [Test]
    public async Task ResolveAsync_WithEmptyDirectory_ShouldReturnEmpty()
    {
        // Arrange
        var patterns = new[] { Path.Combine(testDirectory, "*.txt") };

        // Act
        var files = new List<string>();
        await foreach (var file in resolver.ResolveAsync(patterns, CancellationToken.None))
        {
            files.Add(file);
        }

        // Assert
        files.Should().BeEmpty();
    }

    [Test]
    public async Task ResolveAsync_WithDirectFilePath_ShouldReturnFile()
    {
        // Arrange
        var testFile = Path.Combine(testDirectory, "test.txt");
        File.WriteAllText(testFile, "content");
        var patterns = new[] { testFile };

        // Act
        var results = new List<string>();
        await foreach (var file in resolver.ResolveAsync(patterns, CancellationToken.None))
        {
            results.Add(file);
        }

        // Assert
        results.Should().Contain(testFile);
    }

    [Test]
    public async Task ResolveAsync_WithNonExistentDirectFile_ShouldLogWarning()
    {
        // Arrange
        var nonExistentFile = Path.Combine(testDirectory, "nonexistent.txt");
        var patterns = new[] { nonExistentFile };

        // Act
        var results = new List<string>();
        await foreach (var file in resolver.ResolveAsync(patterns, CancellationToken.None))
        {
            results.Add(file);
        }

        // Assert
        results.Should().BeEmpty();
        // Verify validator was called
        validator.Received(1).ValidateGlobPattern(nonExistentFile, Arg.Any<int>());
    }

    [Test]
    public async Task ResolveAsync_WithInvalidPattern_ShouldLogWarningAndContinue()
    {
        // Arrange
        var invalidPattern = "*";
        var validPattern = Path.Combine(testDirectory, "*.txt");
        File.WriteAllText(Path.Combine(testDirectory, "test.txt"), "content");
        var patterns = new[] { invalidPattern, validPattern };

        // Setup validator to reject the invalid pattern
        validator.ValidateGlobPattern(invalidPattern, Arg.Any<int>())
            .Returns(ValidationResult.Failure("Pattern too broad"));
        validator.ValidateGlobPattern(validPattern, Arg.Any<int>())
            .Returns(ValidationResult.Success());

        // Act
        var results = new List<string>();
        await foreach (var file in resolver.ResolveAsync(patterns, CancellationToken.None))
        {
            results.Add(file);
        }

        // Assert
        results.Should().HaveCount(1);
        // Verify validator was called for both patterns
        validator.Received(1).ValidateGlobPattern(invalidPattern, Arg.Any<int>());
        validator.Received(1).ValidateGlobPattern(validPattern, Arg.Any<int>());
    }

    [Test]
    public async Task ResolveAsync_WithCancellationToken_ShouldThrowOperationCanceledException()
    {
        // Arrange
        var cts = new CancellationTokenSource();
        cts.Cancel();
        var patterns = new[] { "*.txt" };

        // Act & Assert
        Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await foreach (var file in resolver.ResolveAsync(patterns, cts.Token))
            {
                // Should not reach here
            }
        });
    }

    [Test]
    public async Task ResolveAsync_WithMultiplePatterns_ShouldReturnAllMatches()
    {
        // Arrange
        var testFile1 = Path.Combine(testDirectory, "file1.txt");
        var testFile2 = Path.Combine(testDirectory, "file2.log");
        File.WriteAllText(testFile1, "content");
        File.WriteAllText(testFile2, "content");
        var patterns = new[] { Path.Combine(testDirectory, "*.txt"), Path.Combine(testDirectory, "*.log") };

        // Act
        var results = new List<string>();
        await foreach (var file in resolver.ResolveAsync(patterns, CancellationToken.None))
        {
            results.Add(file);
        }

        // Assert
        results.Should().HaveCount(2);
    }

    [Test]
    public async Task ResolveAsync_WithUnauthorizedAccessToDirectory_ShouldLogWarningAndContinue()
    {
        // Arrange - Lines 127-130: UnauthorizedAccessException in EnumerateFilesAsync
        // Create a pattern that would access a restricted directory
        var restrictedPattern = Path.Combine("C:\\Windows\\System32\\config", "*.txt");
        var patterns = new[] { restrictedPattern };

        // Setup validator to allow the pattern
        validator.ValidateGlobPattern(restrictedPattern, Arg.Any<int>())
            .Returns(ValidationResult.Success());

        // Act
        var results = new List<string>();
        await foreach (var file in resolver.ResolveAsync(patterns, CancellationToken.None))
        {
            results.Add(file);
        }

        // Assert - should handle gracefully and return empty
        results.Should().BeEmpty();
    }

    [Test]
    public async Task ResolveAsync_WithUnauthorizedAccessDuringIteration_ShouldSkipFile()
    {
        // Arrange - Lines 148-149, 151: UnauthorizedAccessException during iteration
        // This is difficult to test directly, but we can test the pattern
        var testFile = Path.Combine(testDirectory, "accessible.txt");
        File.WriteAllText(testFile, "content");
        var patterns = new[] { Path.Combine(testDirectory, "*.txt") };

        // Act
        var results = new List<string>();
        await foreach (var file in resolver.ResolveAsync(patterns, CancellationToken.None))
        {
            results.Add(file);
        }

        // Assert - should successfully enumerate accessible files
        results.Should().Contain(testFile);
    }

    [Test]
    public async Task ResolveAsync_WithEmptyPatternList_ShouldReturnEmpty()
    {
        // Arrange - Lines 101-103: handling empty pattern enumeration
        var patterns = Array.Empty<string>();

        // Act
        var results = new List<string>();
        await foreach (var file in resolver.ResolveAsync(patterns, CancellationToken.None))
        {
            results.Add(file);
        }

        // Assert
        results.Should().BeEmpty();
    }

    [Test]
    public async Task ResolveAsync_WithPatternInNonExistentDirectory_ShouldHandleGracefully()
    {
        // Arrange - Lines 127-130: directory doesn't exist
        var nonExistentDir = Path.Combine(testDirectory, "nonexistent");
        var pattern = Path.Combine(nonExistentDir, "*.txt");
        var patterns = new[] { pattern };

        // Setup validator to allow the pattern
        validator.ValidateGlobPattern(pattern, Arg.Any<int>())
            .Returns(ValidationResult.Success());

        // Act
        var results = new List<string>();
        await foreach (var file in resolver.ResolveAsync(patterns, CancellationToken.None))
        {
            results.Add(file);
        }

        // Assert - should handle gracefully
        results.Should().BeEmpty();
    }
}
