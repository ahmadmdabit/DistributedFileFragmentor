using DistributedFileFragmentor.Domain.ValueObjects;
using FluentAssertions;
using NUnit.Framework;

namespace DistributedFileFragmentor.Domain.Tests.ValueObjects;

[TestFixture]
public class ValueObjectTests
{
    [Test]
    public void FileHash_Should_Store_Value_And_CoverConstructor()
    {
        // Arrange
        var hashValue = "a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2c3d4e5f6a1b2";

        // Act
        var sut = new FileHash(hashValue); // Covers line 8 of FileHash.cs

        // Assert
        sut.Value.Should().Be(hashValue);
    }

    [Test]
    public void StorageReference_Should_Store_Value_And_CoverConstructor()
    {
        // Arrange
        var referenceValue = "C:\\Storage\\chunk_001.bin";

        // Act
        var sut = new StorageReference(referenceValue); // Covers line 8 of StorageReference.cs

        // Assert
        sut.Value.Should().Be(referenceValue);
    }

    [Test]
    public void StorageReference_Should_Store_Value()
    {
        // Arrange
        var referenceValue = "C:\\Storage\\chunk.bin";

        // Act
        var sut = new StorageReference(referenceValue); // Covers line 8 of StorageReference.cs

        // Assert
        sut.Value.Should().Be(referenceValue);
    }

    [Test]
    public void StorageReference_WithClause_ShouldCreateNewInstance()
    {
        // Arrange
        var original = new StorageReference("ref1");

        // Act - Covers line 8 setter via with expression
        var modified = original with { Value = "ref2" };

        // Assert
        modified.Value.Should().Be("ref2");
        original.Value.Should().Be("ref1");
    }
}