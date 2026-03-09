using System.Text;

using DistributedFileFragmentor.Infrastructure.Hashing;
using FluentAssertions;
using NSubstitute;
using NUnit.Framework;

namespace DistributedFileFragmentor.Infrastructure.Tests.Hashing;

[TestFixture]
public class Sha256StreamHasherTests
{
    private Sha256StreamHasher _hasher;

    [SetUp]
    public void SetUp()
    {
        _hasher = new Sha256StreamHasher();
    }

    [Test]
    public async Task ComputeSha256Async_ShouldThrowArgumentException_WhenStreamIsNotReadable()
    {
        // Arrange: Mock a stream that reports CanRead as false (Covers lines 10-11)
        var unreadableStream = Substitute.For<Stream>();
        unreadableStream.CanRead.Returns(false);

        // Act
        Func<Task> act = async () => await _hasher.ComputeSha256Async(unreadableStream);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("Stream must be readable. (Parameter 'stream')");
    }

    [Test]
    public async Task ComputeSha256Async_ShouldThrowArgumentException_WhenStreamIsNotSeekable()
    {
        // Arrange: Mock a stream that is readable but not seekable (Covers lines 12-13)
        var unseekableStream = Substitute.For<Stream>();
        unseekableStream.CanRead.Returns(true);
        unseekableStream.CanSeek.Returns(false);

        // Act
        Func<Task> act = async () => await _hasher.ComputeSha256Async(unseekableStream);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("Stream must be seekable. (Parameter 'stream')");
    }

    [Test]
    public async Task ComputeSha256Async_ShouldReturnCorrectHashAndResetPosition_WhenStreamIsValid()
    {
        // Arrange
        var content = "DistributedFileFragmentor";
        var contentBytes = Encoding.UTF8.GetBytes(content);
        using var stream = new MemoryStream(contentBytes);

        // Move position to end to verify the hasher resets it to 0
        stream.Position = stream.Length;

        // Act
        var result = await _hasher.ComputeSha256Async(stream);

        // Assert
        // 1. Verify the hash value is correct
        result.Value.Should().NotBeNullOrEmpty();
        result.Value.Length.Should().Be(64);

        // 2. Verify the stream position was reset to 0 at the end
        stream.Position.Should().Be(0);

        // 3. Verify specific known hash for "DistributedFileFragmentor"
        // The actual SHA256 for this string is:
        result.Value.Should().Be("69dd8e4707c77ce2b3c52d831b5dc40a998051f6feaabfa8601f591b4f0530c1");
    }
}