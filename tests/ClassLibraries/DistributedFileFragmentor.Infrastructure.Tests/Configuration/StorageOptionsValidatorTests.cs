using DistributedFileFragmentor.Infrastructure.Configuration;
using FluentAssertions;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace DistributedFileFragmentor.Infrastructure.Tests.Configuration;

[TestFixture]
public class StorageOptionsValidatorTests
{
    private StorageOptionsValidator validator;

    [SetUp]
    public void SetUp()
    {
        validator = new StorageOptionsValidator();
    }

    [Test]
    public void Validate_WithNullOptions_ShouldReturnFail()
    {
        // Act
        var result = validator.Validate(null, null!);

        // Assert
        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("StorageOptions cannot be null");
    }

    [Test]
    public void Validate_WithValidOptions_ShouldReturnSuccess()
    {
        // Arrange
        var options = new StorageOptions
        {
            FileSystem = new FileSystemStorageOptions { BasePath = "/valid/path" }
        };

        // Act
        var result = validator.Validate(null, options);

        // Assert
        result.Succeeded.Should().BeTrue();
    }

    [Test]
    public void Validate_WithNullFileSystem_ShouldReturnFail()
    {
        // Arrange
        var options = new StorageOptions { FileSystem = null! };

        // Act
        var result = validator.Validate(null, options);

        // Assert
        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("FileSystem storage configuration is required");
    }

    [Test]
    public void Validate_WithValidName_ShouldIgnoreName()
    {
        // Arrange
        var options = new StorageOptions
        {
            FileSystem = new FileSystemStorageOptions { BasePath = "/valid/path" }
        };

        // Act
        var result = validator.Validate("CustomName", options);

        // Assert
        result.Succeeded.Should().BeTrue();
    }

    [Test]
    public void Validate_WithNullFileSystemProperty_ShouldFail()
    {
        // Arrange
        var options = new StorageOptions();
        options.FileSystem = null!;

        // Act
        var result = validator.Validate(null, options);

        // Assert
        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("FileSystem storage configuration is required");
    }

    [Test]
    public void Validate_WithNullOptionsAndNullName_ShouldHandleGracefully()
    {
        // Act
        var result = validator.Validate(null, null!);

        // Assert
        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().NotBeNullOrEmpty();
    }
}
