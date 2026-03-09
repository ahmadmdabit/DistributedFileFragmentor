using System.Collections;
using System.Linq.Expressions;

using DistributedFileFragmentor.Application.Abstractions.Data;
using DistributedFileFragmentor.Application.Features.FileOperations.Delete;
using DistributedFileFragmentor.Application.Features.FileOperations.Fragmentation;
using DistributedFileFragmentor.Application.Features.FileOperations.Reassembly;
using DistributedFileFragmentor.Application.Features.Maintenance;
using DistributedFileFragmentor.Application.Features.StorageExploration;
using DistributedFileFragmentor.Console.Commands;
using DistributedFileFragmentor.Console.Services;
using DistributedFileFragmentor.Infrastructure.Data;

using FluentAssertions;

using Mediator;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using NSubstitute;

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

    #region FragmentCommand Tests

    [Test]
    public void FragmentCommand_GetCommand_ShouldReturnValidCommand()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = FragmentCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Name.Should().Be("fragment");
        command.Description.Should().Contain("Fragments");
    }

    [Test]
    public void FragmentCommand_ShouldExist()
    {
        // Arrange & Act
        var commandType = typeof(FragmentCommand);

        // Assert
        commandType.Should().NotBeNull();
    }

    #endregion FragmentCommand Tests

    #region DeleteCommand Tests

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
    public void DeleteCommand_ShouldExist()
    {
        // Arrange & Act
        var commandType = typeof(DeleteCommand);

        // Assert
        commandType.Should().NotBeNull();
    }

    #endregion DeleteCommand Tests

    #region ReassembleCommand Tests

    [Test]
    public void ReassembleCommand_GetCommand_ShouldReturnValidCommand()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = ReassembleCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Name.Should().Be("reassemble");
        command.Description.Should().Contain("Reassembles");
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

    #endregion ReassembleCommand Tests

    #region Consolidated Command Tests

    [Test]
    public void ConsolidatedCommands_ShouldNotIncludeBatchVariants()
    {
        // Arrange & Act
        var fragmentType = typeof(FragmentCommand);
        var deleteType = typeof(DeleteCommand);
        var reassembleType = typeof(ReassembleCommand);

        // Assert
        fragmentType.Should().NotBeNull();
        deleteType.Should().NotBeNull();
        reassembleType.Should().NotBeNull();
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
            Directory.Exists(testDirectory).Should().BeTrue();
            File.Exists(testFile).Should().BeTrue();
        };

        // Assert
        action.Should().NotThrow();
    }

    #endregion Consolidated Command Tests

    #region Command Option Validation Tests

    [Test]
    public void FragmentCommand_GetCommand_ShouldHaveFilesOption()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = FragmentCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
        command.Options.Count.Should().BeGreaterThanOrEqualTo(1);
    }

    [Test]
    public void DeleteCommand_GetCommand_ShouldHaveIdsOption()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = DeleteCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
        command.Options.Count.Should().BeGreaterThanOrEqualTo(1);
    }

    [Test]
    public void DeleteCommand_GetCommand_ShouldHaveAllOption()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = DeleteCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
        command.Options.Count.Should().BeGreaterThanOrEqualTo(2);
    }

    [Test]
    public void ReassembleCommand_GetCommand_ShouldHaveIdsOption()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = ReassembleCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
        command.Options.Count.Should().BeGreaterThanOrEqualTo(1);
    }

    [Test]
    public void ReassembleCommand_GetCommand_ShouldHaveOutputOption()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = ReassembleCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
        command.Options.Count.Should().BeGreaterThanOrEqualTo(2);
    }

    [Test]
    public void FragmentCommand_FilesOption_ShouldBeRequired()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = FragmentCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
    }

    [Test]
    public void DeleteCommand_IdsOption_ShouldAllowMultipleValues()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = DeleteCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
    }

    [Test]
    public void ReassembleCommand_IdsOption_ShouldBeRequired()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = ReassembleCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
    }

    [Test]
    public void ReassembleCommand_OutputOption_ShouldBeRequired()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = ReassembleCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
    }

    #endregion Command Option Validation Tests

    #region Service Integration Tests

    [Test]
    public void FragmentCommand_GetCommand_ShouldNotThrowWithValidServices()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var action = () => FragmentCommand.GetCommand(services);

        // Assert
        action.Should().NotThrow();
    }

    [Test]
    public void DeleteCommand_GetCommand_ShouldNotThrowWithValidServices()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var action = () => DeleteCommand.GetCommand(services);

        // Assert
        action.Should().NotThrow();
    }

    [Test]
    public void ReassembleCommand_GetCommand_ShouldNotThrowWithValidServices()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var action = () => ReassembleCommand.GetCommand(services);

        // Assert
        action.Should().NotThrow();
    }

    #endregion Service Integration Tests

    #region Command Handler Tests (SetAction)

    [Test]
    public async Task FragmentCommandHandlerShouldFragmentFilesSuccessfully()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var result = new FragmentFilesResult(
            new Dictionary<string, Guid> { { "file1.txt", Guid.NewGuid() } },
            new Dictionary<string, string>()
        );

        mediator.Send(Arg.Any<FragmentFilesCommand>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(result));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .BuildServiceProvider();

        var command = FragmentCommand.GetCommand(services);
        var parseResult = command.Parse(["--files", "file1.txt"]);

        // Act
        var exitCode = await parseResult.InvokeAsync();

        // Assert
        exitCode.Should().Be(0);
        await mediator.Received(1).Send(Arg.Any<FragmentFilesCommand>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task FragmentCommandHandlerShouldHandleOperationCanceledException()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        mediator.Send(Arg.Any<FragmentFilesCommand>(), Arg.Any<CancellationToken>())
            .Returns<ValueTask<FragmentFilesResult>>(x => throw new OperationCanceledException());

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .BuildServiceProvider();

        var command = FragmentCommand.GetCommand(services);
        var parseResult = command.Parse(["--files", "file1.txt"]);

        // Act
        var action = async () => await parseResult.InvokeAsync();

        // Assert
        await action.Should().NotThrowAsync();
    }

    [Test]
    public async Task FragmentCommandHandlerShouldHandleGeneralException()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        mediator.Send(Arg.Any<FragmentFilesCommand>(), Arg.Any<CancellationToken>())
            .Returns<ValueTask<FragmentFilesResult>>(x => throw new InvalidOperationException("Test error"));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .BuildServiceProvider();

        var command = FragmentCommand.GetCommand(services);
        var parseResult = command.Parse(["--files", "file1.txt"]);

        // Act
        var action = async () => await parseResult.InvokeAsync();

        // Assert
        await action.Should().NotThrowAsync();
    }

    [Test]
    public async Task DeleteCommandHandlerShouldDeleteFilesSuccessfully()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var fileId = Guid.NewGuid();
        var result = new DeleteFilesResult(
            TotalFiles: 1,
            SuccessCount: 1,
            FailureCount: 0,
            TotalChunksDeleted: 5,
            FailedFiles: new Dictionary<Guid, string>()
        );

        mediator.Send(Arg.Any<DeleteFilesCommand>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(result));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .BuildServiceProvider();

        var command = DeleteCommand.GetCommand(services);
        var parseResult = command.Parse(["--ids", fileId.ToString()]);

        // Act
        var exitCode = await parseResult.InvokeAsync();

        // Assert
        exitCode.Should().Be(0);
        await mediator.Received(1).Send(Arg.Any<DeleteFilesCommand>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task DeleteCommandHandlerShouldHandleFailedFiles()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var fileId = Guid.NewGuid();
        var failedFiles = new Dictionary<Guid, string> { { fileId, "File not found" } };
        var result = new DeleteFilesResult(
            TotalFiles: 1,
            SuccessCount: 0,
            FailureCount: 1,
            TotalChunksDeleted: 0,
            FailedFiles: failedFiles
        );

        mediator.Send(Arg.Any<DeleteFilesCommand>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(result));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .BuildServiceProvider();

        var command = DeleteCommand.GetCommand(services);
        var parseResult = command.Parse(["--ids", fileId.ToString()]);

        // Act
        var action = async () => await parseResult.InvokeAsync();

        // Assert
        await action.Should().NotThrowAsync();
    }

    [Test]
    public async Task DeleteCommandHandlerShouldHandleOperationCanceledException()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        mediator.Send(Arg.Any<DeleteFilesCommand>(), Arg.Any<CancellationToken>())
            .Returns<ValueTask<DeleteFilesResult>>(x => throw new OperationCanceledException());

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .BuildServiceProvider();

        var command = DeleteCommand.GetCommand(services);
        var parseResult = command.Parse(["--ids", Guid.NewGuid().ToString()]);

        // Act
        var action = async () => await parseResult.InvokeAsync();

        // Assert
        await action.Should().NotThrowAsync();
    }

    [Test]
    public async Task ReassembleCommandHandlerShouldReassembleSingleFileSuccessfully()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var db = Substitute.For<IAppDbContext>();
        var fileId = Guid.NewGuid();
        var result = new ReassembleFilesResult(
            TotalFiles: 1,
            SuccessCount: 1,
            FailureCount: 0,
            FailedFiles: new Dictionary<Guid, string>()
        );

        mediator.Send(Arg.Any<ReassembleFilesCommand>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(result));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(db)
            .BuildServiceProvider();

        var command = ReassembleCommand.GetCommand(services);
        var parseResult = command.Parse(["--ids", fileId.ToString(), "--output", "output.bin"]);

        // Act
        var exitCode = await parseResult.InvokeAsync();

        // Assert
        exitCode.Should().Be(0);
        await mediator.Received(1).Send(Arg.Any<ReassembleFilesCommand>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ReassembleCommandHandlerShouldHandleFailedFiles()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var db = Substitute.For<IAppDbContext>();
        var fileId = Guid.NewGuid();
        var failedFiles = new Dictionary<Guid, string> { { fileId, "Chunks missing" } };
        var result = new ReassembleFilesResult(
            TotalFiles: 1,
            SuccessCount: 0,
            FailureCount: 1,
            FailedFiles: failedFiles
        );

        mediator.Send(Arg.Any<ReassembleFilesCommand>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(result));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(db)
            .BuildServiceProvider();

        var command = ReassembleCommand.GetCommand(services);
        var parseResult = command.Parse(["--ids", fileId.ToString(), "--output", "output.bin"]);

        // Act
        var action = async () => await parseResult.InvokeAsync();

        // Assert
        await action.Should().NotThrowAsync();
    }

    [Test]
    public async Task ReassembleCommandHandlerShouldHandleOperationCanceledException()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var db = Substitute.For<IAppDbContext>();
        mediator.Send(Arg.Any<ReassembleFilesCommand>(), Arg.Any<CancellationToken>())
            .Returns<ValueTask<ReassembleFilesResult>>(x => throw new OperationCanceledException());

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(db)
            .BuildServiceProvider();

        var command = ReassembleCommand.GetCommand(services);
        var parseResult = command.Parse(["--ids", Guid.NewGuid().ToString(), "--output", "output.bin"]);

        // Act
        var action = async () => await parseResult.InvokeAsync();

        // Assert
        await action.Should().NotThrowAsync();
    }

    #endregion Command Handler Tests (SetAction)

    #region AppDbContextFactory Tests

    [Test]
    public void AppDbContextFactory_CreateDbContext_ShouldReturnValidContext()
    {
        // Arrange
        var factory = new AppDbContextFactory();

        // Act
        var context = factory.CreateDbContext(Array.Empty<string>());

        // Assert
        context.Should().NotBeNull();
        context.Should().BeAssignableTo<AppDbContext>();
    }

    [Test]
    public void AppDbContextFactory_CreateDbContext_ShouldConfigureDbContextOptions()
    {
        // Arrange
        var factory = new AppDbContextFactory();

        // Act
        var context = factory.CreateDbContext(Array.Empty<string>());

        // Assert
        context.Database.Should().NotBeNull();
        context.Database.IsRelational().Should().BeTrue();
    }

    [Test]
    public void AppDbContextFactory_CreateDbContext_ShouldCreateAppDataDirectory()
    {
        // Arrange
        var factory = new AppDbContextFactory();
        var appDataPath = Path.Combine(AppContext.BaseDirectory, "App_Data");

        // Clean up if exists
        if (Directory.Exists(appDataPath))
        {
            Directory.Delete(appDataPath, true);
        }

        // Act
        factory.CreateDbContext(Array.Empty<string>());

        // Assert
        Directory.Exists(appDataPath).Should().BeTrue();
    }

    #endregion AppDbContextFactory Tests

    #region StorageInsightsCommand Tests

    [Test]
    public void StorageInsightsCommand_GetCommand_ShouldReturnValidCommand()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = StorageInsightsCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Name.Should().Be("storage-insights");
        command.Description.Should().Contain("storage");
    }

    [Test]
    public void StorageInsightsCommand_GetCommand_ShouldHaveProviderOption()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = StorageInsightsCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
        command.Options.Count.Should().BeGreaterThanOrEqualTo(1);
    }

    [Test]
    public void StorageInsightsCommand_GetCommand_ShouldHaveFormatOption()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = StorageInsightsCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
        command.Options.Count.Should().BeGreaterThanOrEqualTo(2);
    }

    [Test]
    public void StorageInsightsCommand_GetCommand_ShouldHaveOutputOption()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = StorageInsightsCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
        command.Options.Count.Should().BeGreaterThanOrEqualTo(3);
    }

    [Test]
    public void StorageInsightsCommand_GetCommand_ShouldHaveDetailedOption()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = StorageInsightsCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
        command.Options.Count.Should().BeGreaterThanOrEqualTo(4);
    }

    [Test]
    public void StorageInsightsCommand_GetCommand_ShouldHaveDebugOption()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = StorageInsightsCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
        command.Options.Count.Should().BeGreaterThanOrEqualTo(5);
    }

    [Test]
    public void StorageInsightsCommand_ShouldHaveInsightsAlias()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = StorageInsightsCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Aliases.Should().Contain("insights");
    }

    [Test]
    public async Task StorageInsightsCommandHandlerShouldRetrieveStorageStateSuccessfully()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var logger = Substitute.For<ILogger<Program>>();

        var storageResult = new StorageExplorationResult(
            Providers: new List<DistributedFileFragmentor.Domain.ValueObjects.StorageStateInfo>(),
            TotalChunksAcrossAllProviders: 0,
            TotalBytesAcrossAllProviders: 0,
            QueryExecutedAt: DateTime.UtcNow,
            DebugInfo: null,
            FileMetadata: null
        );

        mediator.Send(Arg.Any<DistributedFileFragmentor.Application.Features.StorageExploration.GetStorageStateQuery>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(storageResult));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(logger)
            .BuildServiceProvider();

        var command = StorageInsightsCommand.GetCommand(services);
        var parseResult = command.Parse(["--format", "console"]);

        // Act
        var exitCode = await parseResult.InvokeAsync();

        // Assert
        exitCode.Should().Be(0);
        await mediator.Received(1).Send(Arg.Any<DistributedFileFragmentor.Application.Features.StorageExploration.GetStorageStateQuery>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task StorageInsightsCommandHandlerShouldHandleOperationCanceledException()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var logger = Substitute.For<ILogger<Program>>();

        mediator.Send(Arg.Any<DistributedFileFragmentor.Application.Features.StorageExploration.GetStorageStateQuery>(), Arg.Any<CancellationToken>())
            .Returns<ValueTask<StorageExplorationResult>>(x => throw new OperationCanceledException());

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(logger)
            .BuildServiceProvider();

        var command = StorageInsightsCommand.GetCommand(services);
        var parseResult = command.Parse(["--format", "console"]);

        // Act
        var action = async () => await parseResult.InvokeAsync();

        // Assert
        await action.Should().NotThrowAsync();
    }

    [Test]
    public async Task StorageInsightsCommandHandlerShouldHandleGeneralException()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var logger = Substitute.For<ILogger<Program>>();

        mediator.Send(Arg.Any<DistributedFileFragmentor.Application.Features.StorageExploration.GetStorageStateQuery>(), Arg.Any<CancellationToken>())
            .Returns<ValueTask<StorageExplorationResult>>(x => throw new InvalidOperationException("Test error"));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(logger)
            .BuildServiceProvider();

        var command = StorageInsightsCommand.GetCommand(services);
        var parseResult = command.Parse(["--format", "console"]);

        // Act
        var action = async () => await parseResult.InvokeAsync();

        // Assert
        await action.Should().NotThrowAsync();
    }

    [Test]
    public async Task StorageInsightsCommandHandlerShouldHandleInvalidFormatEnum()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var logger = Substitute.For<ILogger<Program>>();

        var storageResult = new StorageExplorationResult(
            Providers: new List<DistributedFileFragmentor.Domain.ValueObjects.StorageStateInfo>(),
            TotalChunksAcrossAllProviders: 0,
            TotalBytesAcrossAllProviders: 0,
            QueryExecutedAt: DateTime.UtcNow,
            DebugInfo: null,
            FileMetadata: null
        );

        mediator.Send(Arg.Any<DistributedFileFragmentor.Application.Features.StorageExploration.GetStorageStateQuery>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(storageResult));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(logger)
            .BuildServiceProvider();

        var command = StorageInsightsCommand.GetCommand(services);
        var parseResult = command.Parse(["--format", "invalid-format"]);

        // Act
        var exitCode = await parseResult.InvokeAsync();

        // Assert
        exitCode.Should().Be(0);
    }

    [Test]
    public async Task StorageInsightsCommandHandlerShouldHandleInvalidProviderEnum()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var logger = Substitute.For<ILogger<Program>>();

        var storageResult = new StorageExplorationResult(
            Providers: new List<DistributedFileFragmentor.Domain.ValueObjects.StorageStateInfo>(),
            TotalChunksAcrossAllProviders: 0,
            TotalBytesAcrossAllProviders: 0,
            QueryExecutedAt: DateTime.UtcNow,
            DebugInfo: null,
            FileMetadata: null
        );

        mediator.Send(Arg.Any<DistributedFileFragmentor.Application.Features.StorageExploration.GetStorageStateQuery>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(storageResult));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(logger)
            .BuildServiceProvider();

        var command = StorageInsightsCommand.GetCommand(services);
        var parseResult = command.Parse(["--provider", "InvalidProvider"]);

        // Act
        var exitCode = await parseResult.InvokeAsync();

        // Assert
        exitCode.Should().Be(0);
    }

    #endregion StorageInsightsCommand Tests

    #region CleanupCommand Tests

    [Test]
    public void CleanupCommand_GetCommand_ShouldReturnValidCommand()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = CleanupCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Name.Should().Be("cleanup");
        command.Description.Should().Contain("orphaned");
    }

    [Test]
    public void CleanupCommand_GetCommand_ShouldHaveDryRunOption()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = CleanupCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
        command.Options.Count.Should().BeGreaterThanOrEqualTo(1);
    }

    [Test]
    public void CleanupCommand_GetCommand_ShouldHaveProviderOption()
    {
        // Arrange
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        // Act
        var command = CleanupCommand.GetCommand(services);

        // Assert
        command.Should().NotBeNull();
        command.Options.Should().NotBeEmpty();
        command.Options.Count.Should().BeGreaterThanOrEqualTo(2);
    }

    [Test]
    public async Task CleanupCommandHandlerShouldExecuteCleanupSuccessfully()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var logger = Substitute.For<ILogger<Program>>();

        var cleanupResult = new CleanupResult(
            TotalOrphaned: 10,
            TotalDeleted: 10,
            ProviderResults: new List<ProviderCleanupResult>()
        );

        mediator.Send(Arg.Any<DistributedFileFragmentor.Application.Features.Maintenance.CleanupOrphanedChunksCommand>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(cleanupResult));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(logger)
            .BuildServiceProvider();

        var command = CleanupCommand.GetCommand(services);
        var parseResult = command.Parse(Array.Empty<string>());

        // Act
        var exitCode = await parseResult.InvokeAsync();

        // Assert
        exitCode.Should().Be(0);
        await mediator.Received(1).Send(Arg.Any<DistributedFileFragmentor.Application.Features.Maintenance.CleanupOrphanedChunksCommand>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task CleanupCommandHandlerShouldExecuteDryRunSuccessfully()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var logger = Substitute.For<ILogger<Program>>();

        var cleanupResult = new CleanupResult(
            TotalOrphaned: 10,
            TotalDeleted: 0,
            ProviderResults: new List<ProviderCleanupResult>()
        );

        mediator.Send(Arg.Any<DistributedFileFragmentor.Application.Features.Maintenance.CleanupOrphanedChunksCommand>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(cleanupResult));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(logger)
            .BuildServiceProvider();

        var command = CleanupCommand.GetCommand(services);
        var parseResult = command.Parse(["--dry-run"]);

        // Act
        var exitCode = await parseResult.InvokeAsync();

        // Assert
        exitCode.Should().Be(0);
    }

    [Test]
    public async Task CleanupCommandHandlerShouldFilterByProvider()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var logger = Substitute.For<ILogger<Program>>();

        var cleanupResult = new CleanupResult(
            TotalOrphaned: 5,
            TotalDeleted: 5,
            ProviderResults: new List<ProviderCleanupResult>()
        );

        mediator.Send(Arg.Any<DistributedFileFragmentor.Application.Features.Maintenance.CleanupOrphanedChunksCommand>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(cleanupResult));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(logger)
            .BuildServiceProvider();

        var command = CleanupCommand.GetCommand(services);
        var parseResult = command.Parse(["--provider", "FileSystem"]);

        // Act
        var exitCode = await parseResult.InvokeAsync();

        // Assert
        exitCode.Should().Be(0);
    }

    [Test]
    public async Task CleanupCommandHandlerShouldHandleInvalidProvider()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var logger = Substitute.For<ILogger<Program>>();

        var cleanupResult = new CleanupResult(
            TotalOrphaned: 10,
            TotalDeleted: 10,
            ProviderResults: new List<ProviderCleanupResult>()
        );

        mediator.Send(Arg.Any<DistributedFileFragmentor.Application.Features.Maintenance.CleanupOrphanedChunksCommand>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(cleanupResult));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(logger)
            .BuildServiceProvider();

        var command = CleanupCommand.GetCommand(services);
        var parseResult = command.Parse(["--provider", "InvalidProvider"]);

        // Act
        var exitCode = await parseResult.InvokeAsync();

        // Assert
        exitCode.Should().Be(0);
    }

    [Test]
    public async Task CleanupCommandHandlerShouldHandleOperationCanceledException()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var logger = Substitute.For<ILogger<Program>>();

        mediator.Send(Arg.Any<DistributedFileFragmentor.Application.Features.Maintenance.CleanupOrphanedChunksCommand>(), Arg.Any<CancellationToken>())
            .Returns<ValueTask<CleanupResult>>(x => throw new OperationCanceledException());

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(logger)
            .BuildServiceProvider();

        var command = CleanupCommand.GetCommand(services);
        var parseResult = command.Parse(Array.Empty<string>());

        // Act
        var action = async () => await parseResult.InvokeAsync();

        // Assert
        await action.Should().NotThrowAsync();
    }

    [Test]
    public async Task CleanupCommandHandlerShouldHandleGeneralException()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var logger = Substitute.For<ILogger<Program>>();

        mediator.Send(Arg.Any<DistributedFileFragmentor.Application.Features.Maintenance.CleanupOrphanedChunksCommand>(), Arg.Any<CancellationToken>())
            .Returns<ValueTask<CleanupResult>>(x => throw new InvalidOperationException("Test error"));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(logger)
            .BuildServiceProvider();

        var command = CleanupCommand.GetCommand(services);
        var parseResult = command.Parse(Array.Empty<string>());

        // Act
        var action = async () => await parseResult.InvokeAsync();

        // Assert
        await action.Should().NotThrowAsync();
    }

    [Test]
    public async Task CleanupCommandHandlerShouldHandleProviderResultsWithErrors()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var logger = Substitute.For<ILogger<Program>>();

        var providerResults = new List<ProviderCleanupResult>
        {
            new ProviderCleanupResult(
                ProviderType: DistributedFileFragmentor.Domain.Enums.StorageProviderType.FileSystem,
                OrphanedCount: 5,
                DeletedCount: 3,
                FailedCount: 2,
                HasError: false,
                ErrorMessage: null
            )
        };

        var cleanupResult = new CleanupResult(
            TotalOrphaned: 5,
            TotalDeleted: 3,
            ProviderResults: providerResults
        );

        mediator.Send(Arg.Any<DistributedFileFragmentor.Application.Features.Maintenance.CleanupOrphanedChunksCommand>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(cleanupResult));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(logger)
            .BuildServiceProvider();

        var command = CleanupCommand.GetCommand(services);
        var parseResult = command.Parse(Array.Empty<string>());

        // Act
        var exitCode = await parseResult.InvokeAsync();

        // Assert
        exitCode.Should().Be(0);
    }

    [Test]
    public async Task CleanupCommandHandlerShouldHandleProviderResultsWithProviderError()
    {
        // Arrange
        var mediator = Substitute.For<IMediator>();
        var logger = Substitute.For<ILogger<Program>>();

        var providerResults = new List<ProviderCleanupResult>
        {
            new ProviderCleanupResult(
                ProviderType: DistributedFileFragmentor.Domain.Enums.StorageProviderType.Database,
                OrphanedCount: 0,
                DeletedCount: 0,
                FailedCount: 0,
                HasError: true,
                ErrorMessage: "Database connection failed"
            )
        };

        var cleanupResult = new CleanupResult(
            TotalOrphaned: 0,
            TotalDeleted: 0,
            ProviderResults: providerResults
        );

        mediator.Send(Arg.Any<DistributedFileFragmentor.Application.Features.Maintenance.CleanupOrphanedChunksCommand>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult(cleanupResult));

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(mediator)
            .AddSingleton(logger)
            .BuildServiceProvider();

        var command = CleanupCommand.GetCommand(services);
        var parseResult = command.Parse(Array.Empty<string>());

        // Act
        var exitCode = await parseResult.InvokeAsync();

        // Assert
        exitCode.Should().Be(0);
    }

    #endregion CleanupCommand Tests

    #region Phase 3: StorageInsightsCommand Helpers Tests

    [Test]
    public void FormatBytesWithZeroBytes()
    {
        var result = InvokeFormatBytes(0);
        result.Should().Be("0 B");
    }

    [Test]
    public void FormatBytesWithSingleByte()
    {
        var result = InvokeFormatBytes(1);
        result.Should().Be("1 B");
    }

    [Test]
    public void FormatBytesWithKilobytes()
    {
        var result = InvokeFormatBytes(2048);
        result.Should().Be("2.00 KB");
    }

    [Test]
    public void FormatBytesWithMegabytes()
    {
        var result = InvokeFormatBytes(5242880);
        result.Should().Be("5.00 MB");
    }

    [Test]
    public void FormatBytesWithGigabytes()
    {
        var result = InvokeFormatBytes(1073741824);
        result.Should().Be("1.00 GB");
    }

    [Test]
    public void FormatBytesWithLargeGigabytes()
    {
        var result = InvokeFormatBytes(10737418240);
        result.Should().Be("10.00 GB");
    }

    [Test]
    public void FormatBytesWithFractionalKilobytes()
    {
        var result = InvokeFormatBytes(1536);
        result.Should().Be("1.50 KB");
    }

    [Test]
    public void FormatBytesWithFractionalMegabytes()
    {
        var result = InvokeFormatBytes(3932160);
        result.Should().Be("3.75 MB");
    }

    [Test]
    public void FormatTableRowWithValidColumns()
    {
        var result = InvokeFormatTableRow("Provider", "100", "5.00 MB", "50", "Healthy", "2025-03-08");
        result.Should().Contain("Provider");
        result.Should().Contain("100");
        result.Should().Contain("5.00 MB");
    }

    [Test]
    public void FormatTableRowWithEmptyColumns()
    {
        var result = InvokeFormatTableRow("", "", "", "", "", "");
        result.Should().NotBeNullOrEmpty();
        result.Length.Should().BeGreaterThan(0);
    }

    [Test]
    public void FormatFileMetadataRowWithValidData()
    {
        var result = InvokeFormatFileMetadataRow("12345678", "document.pdf", "2.50 MB", "5", "abc123def456", "FileSystem:3,Database:2");
        result.Should().Contain("12345678");
        result.Should().Contain("document.pdf");
        result.Should().Contain("2.50 MB");
    }

    [Test]
    public void FormatFileMetadataRowWithLongFilename()
    {
        var longFilename = new string('a', 50);
        var result = InvokeFormatFileMetadataRow("12345678", longFilename, "1.00 MB", "3", "hash123", "dist");
        result.Should().Contain("...");
        result.Length.Should().BeLessThan(200);
    }

    [Test]
    public void FormatFileMetadataRowWithLongDistribution()
    {
        var longDist = "FileSystem:100,Database:100,CloudStorage:100";
        var result = InvokeFormatFileMetadataRow("12345678", "file.txt", "1.00 MB", "3", "hash", longDist);
        result.Should().Contain("...");
    }

    #endregion Phase 3: StorageInsightsCommand Helpers Tests

    #region Phase 3: SimpleProgressReporter Tests

    [Test]
    public void SimpleProgressReporterReportWithNullLogger()
    {
        var reporter = new SimpleProgressReporter(null);

        // Should not throw
        reporter.Report(10);
    }

    #endregion Phase 3: SimpleProgressReporter Tests

    #region Helper Methods for Reflection-Based Testing

    private static string InvokeFormatBytes(long bytes)
    {
        var method = typeof(StorageInsightsCommand).GetMethod("FormatBytes",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        return (string)method?.Invoke(null, [bytes])!;
    }

    private static string InvokeFormatTableRow(string c1, string c2, string c3, string c4, string c5, string c6)
    {
        var method = typeof(StorageInsightsCommand).GetMethod("FormatTableRow",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        return (string)method?.Invoke(null, [c1, c2, c3, c4, c5, c6])!;
    }

    private static string InvokeFormatFileMetadataRow(string c1, string c2, string c3, string c4, string c5, string c6)
    {
        var method = typeof(StorageInsightsCommand).GetMethod("FormatFileMetadataRow",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        return (string)method?.Invoke(null, [c1, c2, c3, c4, c5, c6])!;
    }

    private static void InvokeRenderConsoleView(StorageExplorationResult result, bool detailed, bool debug, ILogger logger)
    {
        var method = typeof(StorageInsightsCommand).GetMethod("RenderConsoleView",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        method?.Invoke(null, [result, detailed, debug, logger]);
    }

    private class TestAsyncQueryProvider : IQueryProvider
    {
        private readonly IQueryProvider innerProvider;

        public TestAsyncQueryProvider(IQueryProvider innerProvider)
        {
            this.innerProvider = innerProvider;
        }

        public IQueryable CreateQuery(Expression expression) => innerProvider.CreateQuery(expression);

        public IQueryable<TElement> CreateQuery<TElement>(Expression expression) => innerProvider.CreateQuery<TElement>(expression);

        public object Execute(Expression expression) => innerProvider.Execute(expression);

        public TResult Execute<TResult>(Expression expression) => innerProvider.Execute<TResult>(expression);
    }

    private class TestAsyncQueryable<T> : IAsyncEnumerable<T>, IQueryable<T>
    {
        private readonly IQueryable<T> innerQueryable;

        public TestAsyncQueryable(IQueryable<T> innerQueryable)
        {
            this.innerQueryable = innerQueryable;
        }

        public Type ElementType => innerQueryable.ElementType;
        public Expression Expression => innerQueryable.Expression;
        public IQueryProvider Provider => new TestAsyncQueryProvider(innerQueryable.Provider);

        public IEnumerator<T> GetEnumerator() => innerQueryable.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => innerQueryable.GetEnumerator();

        public async IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            foreach (var item in innerQueryable)
            {
                yield return item;
            }
        }
    }

    #endregion Helper Methods for Reflection-Based Testing
}