using DistributedFileFragmentor.Shared.Common.IO;

using FluentAssertions;

using NUnit.Framework;

namespace DistributedFileFragmentor.Shared.Common.Tests.IO;

[TestFixture]
public class ReadOnlyMemoryStreamTests
{
    // ..............................................................
    //  EXISTING TESTS (unchanged) — included for completeness
    // ..............................................................

    [Test]
    public void Position_Get_ShouldReturnCurrentPosition()
    {
        var data = new byte[] { 10, 20, 30 };
        var sut = new ReadOnlyMemoryStream(data);

        sut.Position = 2;

        sut.Position.Should().Be(2);
    }

    [Test]
    public void Position_Get_InitialValue_ShouldBeZero()
    {
        var data = new byte[] { 10, 20, 30 };
        var sut = new ReadOnlyMemoryStream(data);

        var position = sut.Position;

        position.Should().Be(0);
    }

    [Test]
    public void Position_Set_WithNegativeValue_ShouldThrowArgumentOutOfRangeException()
    {
        var data = new byte[] { 10, 20, 30 };
        var sut = new ReadOnlyMemoryStream(data);

        sut.Invoking(s => s.Position = -1)
           .Should().Throw<ArgumentOutOfRangeException>()
           .WithParameterName("value");
    }

    [Test]
    public void Position_Set_WithValueGreaterThanLength_ShouldThrowArgumentOutOfRangeException()
    {
        var data = new byte[] { 10, 20, 30 };
        var sut = new ReadOnlyMemoryStream(data);

        sut.Invoking(s => s.Position = 100)
           .Should().Throw<ArgumentOutOfRangeException>()
           .WithParameterName("value");
    }

    [Test]
    public void Position_Set_WithValidValue_ShouldUpdatePosition()
    {
        var data = new byte[] { 10, 20, 30 };
        var sut = new ReadOnlyMemoryStream(data);

        sut.Position = 1;

        sut.Position.Should().Be(1);
    }

    [Test]
    public void Read_LegacyOverload_ShouldReadIntoBuffer()
    {
        var data = new byte[] { 1, 2, 3, 4, 5 };
        var sut = new ReadOnlyMemoryStream(data);
        var buffer = new byte[3];

        int bytesRead = sut.Read(buffer, 0, 3);

        bytesRead.Should().Be(3);
        buffer[0].Should().Be(1);
        buffer[2].Should().Be(3);
        sut.Position.Should().Be(3);
    }

    [Test]
    public void Seek_ShouldSupportAllOrigins()
    {
        var data = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
        var sut = new ReadOnlyMemoryStream(data);

        sut.Seek(2, SeekOrigin.Begin).Should().Be(2);
        sut.Seek(3, SeekOrigin.Current).Should().Be(5);
        sut.Seek(-1, SeekOrigin.End).Should().Be(9);
        sut.Position.Should().Be(9);
    }

    [Test]
    public void Seek_BeforeBeginning_ShouldThrowIOException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[5]);

        sut.Invoking(s => s.Seek(-1, SeekOrigin.Begin))
           .Should().Throw<IOException>()
           .WithMessage("Seek position is outside the bounds of the stream.");
    }

    [Test]
    public void Seek_InvalidOrigin_ShouldThrowArgumentOutOfRangeException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[5]);

        sut.Invoking(s => s.Seek(0, (SeekOrigin)99))
           .Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void UnsupportedOperations_ShouldBehaveCorrectly()
    {
        var sut = new ReadOnlyMemoryStream(new byte[5]);

        sut.Flush();

        sut.Invoking(s => s.SetLength(10))
           .Should().Throw<NotSupportedException>();

        sut.Invoking(s => s.Write(new byte[1], 0, 1))
           .Should().Throw<NotSupportedException>();
    }

    [Test]
    public void CanWrite_ShouldAlwaysBeFalse()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1, 2, 3 });

        sut.CanWrite.Should().BeFalse();
    }

    // ..............................................................
    //  NEW TESTS — Capabilities Properties
    // ..............................................................

    [Test]
    public void CanRead_BeforeDispose_ShouldReturnTrue()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });

        sut.CanRead.Should().BeTrue();
    }

    [Test]
    public void CanSeek_BeforeDispose_ShouldReturnTrue()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });

        sut.CanSeek.Should().BeTrue();
    }

    [Test]
    public void CanRead_AfterDispose_ShouldReturnFalse()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.CanRead.Should().BeFalse();
    }

    [Test]
    public void CanSeek_AfterDispose_ShouldReturnFalse()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.CanSeek.Should().BeFalse();
    }

    [Test]
    public void CanWrite_AfterDispose_ShouldStillReturnFalse()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.CanWrite.Should().BeFalse();
    }

    // ..............................................................
    //  NEW TESTS — Length Property
    // ..............................................................

    [Test]
    public void Length_ShouldReturnMemoryLength()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1, 2, 3, 4, 5 });

        sut.Length.Should().Be(5);
    }

    [Test]
    public void Length_AfterDispose_ShouldThrowObjectDisposedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.Invoking(s => { _ = s.Length; })
           .Should().Throw<ObjectDisposedException>();
    }

    // ..............................................................
    //  NEW TESTS — Dispose Guards
    // ..............................................................

    [Test]
    public void Dispose_CalledMultipleTimes_ShouldNotThrow()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.Invoking(s => s.Dispose()).Should().NotThrow();
    }

    [Test]
    public void Position_Get_AfterDispose_ShouldThrowObjectDisposedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.Invoking(s => { _ = s.Position; })
           .Should().Throw<ObjectDisposedException>();
    }

    [Test]
    public void Position_Set_AfterDispose_ShouldThrowObjectDisposedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.Invoking(s => s.Position = 0)
           .Should().Throw<ObjectDisposedException>();
    }

    [Test]
    public void Read_ByteArray_AfterDispose_ShouldThrowObjectDisposedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.Invoking(s => s.Read(new byte[1], 0, 1))
           .Should().Throw<ObjectDisposedException>();
    }

    [Test]
    public void Read_Span_AfterDispose_ShouldThrowObjectDisposedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.Invoking(s => s.Read(new byte[1].AsSpan()))
           .Should().Throw<ObjectDisposedException>();
    }

    [Test]
    public void ReadByte_AfterDispose_ShouldThrowObjectDisposedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.Invoking(s => s.ReadByte())
           .Should().Throw<ObjectDisposedException>();
    }

    [Test]
    public void Seek_AfterDispose_ShouldThrowObjectDisposedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.Invoking(s => s.Seek(0, SeekOrigin.Begin))
           .Should().Throw<ObjectDisposedException>();
    }

    [Test]
    public void ReadAsync_ByteArray_AfterDispose_ShouldThrowObjectDisposedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.Invoking(s => s.ReadAsync(new byte[1], 0, 1).GetAwaiter().GetResult())
           .Should().Throw<ObjectDisposedException>();
    }

    [Test]
    public void ReadAsync_Memory_AfterDispose_ShouldThrowObjectDisposedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.Invoking(s => s.ReadAsync(new byte[1].AsMemory()))
           .Should().Throw<ObjectDisposedException>();
    }

    [Test]
    public void CopyTo_AfterDispose_ShouldThrowObjectDisposedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.Invoking(s => s.CopyTo(new MemoryStream()))
           .Should().Throw<ObjectDisposedException>();
    }

    [Test]
    public void CopyToAsync_AfterDispose_ShouldThrowObjectDisposedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.Invoking(s => s.CopyToAsync(new MemoryStream()).GetAwaiter().GetResult())
           .Should().Throw<ObjectDisposedException>();
    }

    [Test]
    public void FlushAsync_AfterDispose_ShouldThrowObjectDisposedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Dispose();

        sut.Invoking(s => s.FlushAsync().GetAwaiter().GetResult())
           .Should().Throw<ObjectDisposedException>();
    }

    // ..............................................................
    //  NEW TESTS — ReadByte
    // ..............................................................

    [Test]
    public void ReadByte_ShouldReturnByteAndAdvancePosition()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 42, 99 });

        sut.ReadByte().Should().Be(42);
        sut.Position.Should().Be(1);
        sut.ReadByte().Should().Be(99);
        sut.Position.Should().Be(2);
    }

    [Test]
    public void ReadByte_AtEndOfStream_ShouldReturnNegativeOne()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Position = 1;

        sut.ReadByte().Should().Be(-1);
    }

    // ..............................................................
    //  NEW TESTS — Read(Span<byte>) Direct
    // ..............................................................

    [Test]
    public void Read_Span_ShouldReadAndAdvancePosition()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 10, 20, 30, 40 });
        var buffer = new byte[2];

        int bytesRead = sut.Read(buffer.AsSpan());

        bytesRead.Should().Be(2);
        buffer[0].Should().Be(10);
        buffer[1].Should().Be(20);
        sut.Position.Should().Be(2);
    }

    [Test]
    public void Read_Span_AtEndOfStream_ShouldReturnZero()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Position = 1;

        sut.Read(new byte[1].AsSpan()).Should().Be(0);
    }

    // ..............................................................
    //  NEW TESTS — ReadAsync
    // ..............................................................

    [Test]
    public async Task ReadAsync_ByteArray_ShouldReadAndAdvancePosition()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1, 2, 3, 4 });
        var buffer = new byte[2];

        int bytesRead = await sut.ReadAsync(buffer, 0, 2);

        bytesRead.Should().Be(2);
        buffer[0].Should().Be(1);
        buffer[1].Should().Be(2);
        sut.Position.Should().Be(2);
    }

    [Test]
    public async Task ReadAsync_ByteArray_Cancelled_ShouldThrow()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Func<Task> act = () => sut.ReadAsync(new byte[1], 0, 1, cts.Token);

        await act.Should().ThrowAsync<TaskCanceledException>();
    }

    [Test]
    public async Task ReadAsync_Memory_ShouldReadAndAdvancePosition()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 5, 6, 7 });
        var buffer = new byte[2];

        int bytesRead = await sut.ReadAsync(buffer.AsMemory());

        bytesRead.Should().Be(2);
        buffer[0].Should().Be(5);
        buffer[1].Should().Be(6);
        sut.Position.Should().Be(2);
    }

    [Test]
    public async Task ReadAsync_Memory_Cancelled_ShouldThrow()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Func<Task> act = async () => await sut.ReadAsync(new byte[1].AsMemory(), cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Test]
    public async Task ReadExactlyAsync_Memory_Cancelled_ShouldThrow()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Func<Task> act = async () => await sut.ReadExactlyAsync(new byte[1].AsMemory(), cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    // ..............................................................
    //  NEW TESTS — CopyTo
    // ..............................................................

    [Test]
    public void CopyTo_WithRemainingData_ShouldCopyToDestination()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1, 2, 3, 4, 5 });
        sut.Position = 2;
        using var dest = new MemoryStream();

        sut.CopyTo(dest);

        dest.ToArray().Should().Equal(3, 4, 5);
        sut.Position.Should().Be(5);
    }

    [Test]
    public void CopyTo_AtEndOfStream_ShouldCopyNothing()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1, 2 });
        sut.Position = 2;
        using var dest = new MemoryStream();

        sut.CopyTo(dest);

        dest.ToArray().Should().BeEmpty();
    }

    // ..............................................................
    //  NEW TESTS — CopyToAsync
    // ..............................................................

    [Test]
    public async Task CopyToAsync_SyncDestination_ShouldCopyRemaining()
    {
        // MemoryStream.WriteAsync completes synchronously →
        // covers writeTask.IsCompletedSuccessfully == true branch
        var sut = new ReadOnlyMemoryStream(new byte[] { 10, 20, 30 });
        sut.Position = 1;
        using var dest = new MemoryStream();

        await sut.CopyToAsync(dest);

        dest.ToArray().Should().Equal(20, 30);
        sut.Position.Should().Be(3);
    }

    [Test]
    public async Task CopyToAsync_AsyncDestination_ShouldCopyRemaining()
    {
        // DelayedWriteStream.WriteAsync uses Task.Yield() →
        // covers writeTask.IsCompletedSuccessfully == false → .AsTask() branch
        var sut = new ReadOnlyMemoryStream(new byte[] { 1, 2, 3 });
        using var dest = new DelayedWriteStream();

        await sut.CopyToAsync(dest);

        dest.GetWrittenBytes().Should().Equal(1, 2, 3);
        sut.Position.Should().Be(3);
    }

    [Test]
    public async Task CopyToAsync_AtEndOfStream_ShouldReturnCompletedTask()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        sut.Position = 1;
        using var dest = new MemoryStream();

        await sut.CopyToAsync(dest);

        dest.ToArray().Should().BeEmpty();
    }

    [Test]
    public async Task CopyToAsync_Cancelled_ShouldThrow()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1, 2 });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Func<Task> act = () => sut.CopyToAsync(new MemoryStream(), 4096, cts.Token);

        await act.Should().ThrowAsync<TaskCanceledException>();
    }

    // ..............................................................
    //  NEW TESTS — FlushAsync
    // ..............................................................

    [Test]
    public async Task FlushAsync_ShouldCompleteSuccessfully()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });

        Func<Task> act = () => sut.FlushAsync();

        await act.Should().NotThrowAsync();
    }

    [Test]
    public async Task FlushAsync_Cancelled_ShouldThrow()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Func<Task> act = () => sut.FlushAsync(cts.Token);

        await act.Should().ThrowAsync<TaskCanceledException>();
    }

    // ..............................................................
    //  NEW TESTS — Write Overrides
    // ..............................................................

    [Test]
    public void WriteByte_ShouldThrowNotSupportedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });

        sut.Invoking(s => s.WriteByte(0))
           .Should().Throw<NotSupportedException>();
    }

    [Test]
    public void WriteAsync_ByteArray_ShouldThrowNotSupportedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });

        sut.Invoking(s => s.WriteAsync(new byte[1], 0, 1).GetAwaiter().GetResult())
           .Should().Throw<NotSupportedException>();
    }

    [Test]
    public void WriteAsync_Memory_ShouldThrowNotSupportedException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });

        sut.Invoking(s => s.WriteAsync(new byte[1].AsMemory()))
           .Should().Throw<NotSupportedException>();
    }

    // ..............................................................
    //  NEW TESTS — Seek Additional Branch
    // ..............................................................

    [Test]
    public void Seek_BeyondEnd_ShouldThrowIOException()
    {
        // Covers the `newPosition > _memory.Length` branch of the || condition
        // (existing test only covers `newPosition < 0`)
        var sut = new ReadOnlyMemoryStream(new byte[5]);

        sut.Invoking(s => s.Seek(6, SeekOrigin.Begin))
           .Should().Throw<IOException>();
    }

    // ..............................................................
    //  NEW TESTS — Edge Cases
    // ..............................................................

    [Test]
    public void Read_EmptyMemory_ShouldReturnZero()
    {
        var sut = new ReadOnlyMemoryStream(ReadOnlyMemory<byte>.Empty);

        sut.Read(new byte[1], 0, 1).Should().Be(0);
    }

    [Test]
    public void Position_Set_ToExactlyLength_ShouldSucceed()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1, 2, 3 });

        sut.Position = 3;

        sut.Position.Should().Be(3);
    }

    [Test]
    public void Read_BufferLargerThanRemaining_ShouldReturnPartialData()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1, 2 });
        sut.Position = 1;
        var buffer = new byte[10];

        int bytesRead = sut.Read(buffer, 0, 10);

        bytesRead.Should().Be(1);
        buffer[0].Should().Be(2);
    }

    [Test]
    public void Read_ByteArray_NullBuffer_ShouldThrowArgumentNullException()
    {
        var sut = new ReadOnlyMemoryStream(new byte[] { 1 });

        sut.Invoking(s => s.Read(null!, 0, 1))
           .Should().Throw<ArgumentNullException>();
    }

    // ..............................................................
    //  Test Helper — Forces async ValueTask completion path
    // ..............................................................

    /// <summary>
    /// A stream whose <see cref="WriteAsync(ReadOnlyMemory{byte}, CancellationToken)"/>
    /// completes asynchronously (via <c>Task.Yield</c>), forcing callers through
    /// the <c>ValueTask.AsTask()</c> code path.
    /// </summary>
    private sealed class DelayedWriteStream : MemoryStream
    {
        public override async ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            Write(buffer.Span);
        }

        public byte[] GetWrittenBytes() => ToArray();
    }
}