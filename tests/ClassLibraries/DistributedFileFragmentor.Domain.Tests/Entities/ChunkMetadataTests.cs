using DistributedFileFragmentor.Domain.Entities;
using DistributedFileFragmentor.Domain.ValueObjects;
using FluentAssertions;
using NUnit.Framework;

namespace DistributedFileFragmentor.Domain.Tests.Entities;

[TestFixture]
public class ChunkMetadataTests
{
    [Test]
    public void ChunkMetadata_Properties_Should_Be_Assignable()
    {
        // Arrange
        var id = Guid.NewGuid();
        var fileId = Guid.NewGuid();
        var size = 1024L;
        var parentMetadata = new FileMetadata { Id = fileId };

        // Act
        var sut = new ChunkMetadata
        {
            Id = id,                    // Covers line 14
            FileMetadataId = fileId,    // Covers line 19
            Size = size,                // Covers line 29
            FileMetadata = parentMetadata // Covers line 50
        };

        // Assert
        sut.Id.Should().Be(id);
        sut.FileMetadataId.Should().Be(fileId);
        sut.Size.Should().Be(size);
        sut.FileMetadata.Should().Be(parentMetadata);
    }
}