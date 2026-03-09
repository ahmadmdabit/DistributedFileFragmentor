using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Domain.Entities;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Domain.ValueObjects;
using DistributedFileFragmentor.Infrastructure.Storage.Strategies;

using FluentAssertions;

using NSubstitute;

using NUnit.Framework;

namespace DistributedFileFragmentor.Infrastructure.Tests.Storage;

[TestFixture]
public class RoundRobinDistributionStrategyTests
{
    private RoundRobinDistributionStrategy _strategy;

    [SetUp]
    public void SetUp()
    {
        _strategy = new RoundRobinDistributionStrategy();
    }

    [Test]
    public void SelectProvider_Should_ThrowArgumentException_When_ProvidersListIsNull()
    {
        // Act
        Action act = () => _strategy.SelectProvider(0, null!);

        // Assert (Covers lines 8-11)
        act.Should().Throw<ArgumentException>()
            .WithParameterName("providers");
    }

    [Test]
    public void SelectProvider_Should_ThrowArgumentException_When_ProvidersListIsEmpty()
    {
        // Act
        Action act = () => _strategy.SelectProvider(0, new List<IStorageProvider>());

        // Assert (Covers lines 8-11)
        act.Should().Throw<ArgumentException>()
            .WithParameterName("providers");
    }

    [Test]
    public void SelectProvider_Should_ReturnProvidersInRoundRobinOrder()
    {
        // Arrange (Covers lines 14-16)
        var p1 = Substitute.For<IStorageProvider>();
        var p2 = Substitute.For<IStorageProvider>();
        var providers = new List<IStorageProvider> { p1, p2 };

        // Act & Assert
        _strategy.SelectProvider(0, providers).Should().BeSameAs(p1); // 0 % 2 = 0
        _strategy.SelectProvider(1, providers).Should().BeSameAs(p2); // 1 % 2 = 1
        _strategy.SelectProvider(2, providers).Should().BeSameAs(p1); // 2 % 2 = 0
        _strategy.SelectProvider(3, providers).Should().BeSameAs(p2); // 3 % 2 = 1
    }

    [Test]
    public void FileMetadata_Properties_Should_Be_Covered()
    {
        // Act (Covers lines 24, 39)
        var sut = new FileMetadata
        {
            OriginalFileName = "test.txt",
            CreatedAtUtc = DateTime.UtcNow
        };

        // Assert
        sut.OriginalFileName.Should().Be("test.txt");
        sut.CreatedAtUtc.Should().BeBefore(DateTime.UtcNow.AddSeconds(1));
    }

    [Test]
    public void UploadSession_Properties_Should_Be_Covered()
    {
        // Act (Covers lines 16, 22, 27, 32, 37, 44)
        var id = Guid.NewGuid();
        var hash = new FileHash("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");
        var rowVersion = new byte[] { 1, 2, 3 };
        var now = DateTime.UtcNow;

        var sut = new UploadSession
        {
            Id = id,
            FileHash = hash,
            Status = ProcessStatus.Processing,
            CreatedAtUtc = now,
            LastUpdatedAtUtc = now,
            RowVersion = rowVersion
        };

        // Assert
        sut.Id.Should().Be(id);
        sut.FileHash.Should().Be(hash);
        sut.Status.Should().Be(ProcessStatus.Processing);
        sut.CreatedAtUtc.Should().Be(now);
        sut.LastUpdatedAtUtc.Should().Be(now);
        sut.RowVersion.Should().BeEquivalentTo(rowVersion);
    }
}