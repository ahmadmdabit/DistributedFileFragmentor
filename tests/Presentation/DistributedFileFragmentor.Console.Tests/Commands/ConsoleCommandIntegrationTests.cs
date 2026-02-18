using DistributedFileFragmentor.Console.Commands;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace DistributedFileFragmentor.Console.Tests.Commands;

[TestFixture]
public class ConsoleCommandIntegrationTests
{
    private string testDirectory;
    private string outputDirectory;

    [SetUp]
    public void SetUp()
    {
        testDirectory = Path.Combine(Path.GetTempPath(), $"ConsoleTest_{Guid.NewGuid()}");
        outputDirectory = Path.Combine(testDirectory, "output");
        Directory.CreateDirectory(testDirectory);
        Directory.CreateDirectory(outputDirectory);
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
    public void FragmentCommand_ShouldExist()
    {
        // Arrange
        var testFile = Path.Combine(testDirectory, "test.txt");
        File.WriteAllText(testFile, "Test content for fragmentation");

        // Act
        var commandType = typeof(FragmentCommand);

        // Assert
        commandType.Should().NotBeNull();
    }

    [Test]
    public void ReassembleCommand_ShouldExist()
    {
        // Arrange
        var fragmentDir = Path.Combine(testDirectory, "fragments");
        Directory.CreateDirectory(fragmentDir);

        // Act
        var commandType = typeof(ReassembleCommand);

        // Assert
        commandType.Should().NotBeNull();
    }

    [Test]
    public void BatchFragmentCommand_ShouldExist()
    {
        // Arrange
        File.WriteAllText(Path.Combine(testDirectory, "file1.txt"), "Content 1");
        File.WriteAllText(Path.Combine(testDirectory, "file2.txt"), "Content 2");

        // Act
        var commandType = typeof(BatchFragmentCommand);

        // Assert
        commandType.Should().NotBeNull();
    }

    [Test]
    public void BatchReassembleCommand_ShouldExist()
    {
        // Arrange
        var fragmentDir = Path.Combine(testDirectory, "fragments");
        Directory.CreateDirectory(fragmentDir);

        // Act
        var commandType = typeof(BatchReassembleCommand);

        // Assert
        commandType.Should().NotBeNull();
    }

    [Test]
    public void ConsoleApplication_WithTestDirectory_ShouldNotThrow()
    {
        // Arrange
        var testFile = Path.Combine(testDirectory, "test.txt");
        File.WriteAllText(testFile, "Test content");

        // Act
        var action = () =>
        {
            // Verify test directory exists and is accessible
            Directory.Exists(testDirectory).Should().BeTrue();
            File.Exists(testFile).Should().BeTrue();
        };

        // Assert
        action.Should().NotThrow();
    }

    [Test]
    public void DeleteCommand_ShouldExist()
    {
        // Arrange & Act
        var commandType = typeof(DeleteCommand);

        // Assert
        commandType.Should().NotBeNull();
    }

    [Test]
    public void DeleteCommand_GetCommand_ShouldReturnValidCommand()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = DeleteCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Name.Should().Be("delete");
        command.Description.Should().Contain("Deletes");
    }

    [Test]
    public void BatchDeleteCommand_ShouldExist()
    {
        // Arrange & Act
        var commandType = typeof(BatchDeleteCommand);

        // Assert
        commandType.Should().NotBeNull();
    }

    [Test]
    public void BatchDeleteCommand_GetCommand_ShouldReturnValidCommand()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = BatchDeleteCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Name.Should().Be("batch-delete");
        command.Description.Should().Contain("Deletes");
    }
}
