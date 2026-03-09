using DistributedFileFragmentor.Domain.Entities;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Domain.ValueObjects;

using FluentAssertions;

using NUnit.Framework;

namespace DistributedFileFragmentor.Domain.Tests.Entities;

[TestFixture]
public class EntityTests
{
    [Test]
    public void FileMetadata_Properties_Should_Be_Covered()
    {
        // Act (Covers line 24)
        var sut = new FileMetadata
        {
            OriginalFileName = "my_document.pdf"
        };

        // Assert
        sut.OriginalFileName.Should().Be("my_document.pdf");
    }

    [Test]
    public void FileMetadata_OriginalFileSize_Should_Be_Covered()
    {
        // Act
        var sut = new FileMetadata
        {
            OriginalFileSize = 1024000
        };

        // Assert
        sut.OriginalFileSize.Should().Be(1024000);
    }
}