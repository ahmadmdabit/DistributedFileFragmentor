using DistributedFileFragmentor.Infrastructure.Configuration;
using FluentAssertions;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using System.ComponentModel.DataAnnotations;

namespace DistributedFileFragmentor.Infrastructure.Tests.Configuration;

[TestFixture]
public class StorageOptionsTests
{
    [Test]
    public void StorageOptions_FileSystem_ShouldInitializeWithDefault()
    {
        // Arrange & Act
        var options = new StorageOptions();

        // Assert
        options.FileSystem.Should().NotBeNull();
        options.FileSystem.BasePath.Should().Be(string.Empty);
    }

    [Test]
    public void StorageOptions_FileSystem_ShouldAllowAssignment()
    {
        // Arrange
        var options = new StorageOptions();
        var fileSystemOptions = new FileSystemStorageOptions { BasePath = "/test/path" };

        // Act
        options.FileSystem = fileSystemOptions;

        // Assert
        options.FileSystem.BasePath.Should().Be("/test/path");
    }

    [Test]
    public void FileSystemStorageOptions_BasePath_ShouldInitializeEmpty()
    {
        // Arrange & Act
        var options = new FileSystemStorageOptions();

        // Assert
        options.BasePath.Should().Be(string.Empty);
    }

    [Test]
    public void FileSystemStorageOptions_BasePath_ShouldAllowAssignment()
    {
        // Arrange
        var options = new FileSystemStorageOptions();

        // Act
        options.BasePath = "/valid/path";

        // Assert
        options.BasePath.Should().Be("/valid/path");
    }

    [Test]
    public void StorageOptions_SectionName_ShouldBeCorrect()
    {
        // Assert
        StorageOptions.SectionName.Should().Be("Storage");
    }


}
