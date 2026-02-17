using System.Buffers;
using System.Runtime.CompilerServices;

namespace DistributedFileFragmentor.Shared.Common.IO;

public static class StreamExtensions
{
    /// <summary>
    /// Asynchronously reads the remaining contents of the stream and returns them as a byte array.
    /// </summary>
    /// <remarks>If the stream supports seeking, the method reads from the current position to the end of the
    /// stream. For non-seekable streams, the method reads until the end is reached. The method does not modify the
    /// position of the stream after reading.</remarks>
    /// <param name="source">The stream to read from. The stream must be readable and positioned at the location from which to begin reading.</param>
    /// <param name="cancellationToken">A cancellation token that can be used to cancel the asynchronous read operation.</param>
    /// <returns>A byte array containing the data read from the current position to the end of the stream. The array is empty if
    /// the stream is already at the end.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static async ValueTask<byte[]> ReadStreamToArrayAsync(this Stream source, CancellationToken cancellationToken)
    {
        if (source.CanSeek)
        {
            var length = checked((int)(source.Length - source.Position));
            if (length == 0) return [];

            var buffer = GC.AllocateUninitializedArray<byte>(length);
            await source.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
            return buffer;
        }

        return await source.ReadNonSeekableToArrayAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Asynchronously reads all bytes from a non-seekable stream and returns them as a byte array.
    /// </summary>
    /// <remarks>This method dynamically resizes the internal buffer as needed to accommodate the data read
    /// from the stream. The operation completes when the end of the stream is reached or the cancellation token is
    /// triggered. The caller is responsible for disposing the stream if necessary.</remarks>
    /// <param name="source">The stream from which to read the bytes. The stream must support reading and does not need to support seeking.</param>
    /// <param name="cancellationToken">A cancellation token that can be used to cancel the asynchronous read operation.</param>
    /// <returns>A byte array containing all bytes read from the stream. Returns an empty array if the stream contains no data.</returns>
    public static async ValueTask<byte[]> ReadNonSeekableToArrayAsync(this Stream source, CancellationToken cancellationToken)
    {
        const int initialSize = 81_920;
        var pooledBuffer = ArrayPool<byte>.Shared.Rent(initialSize);
        var totalRead = 0;

        try
        {
            while (true)
            {
                if (totalRead == pooledBuffer.Length)
                {
                    var newBuffer = ArrayPool<byte>.Shared.Rent(checked(pooledBuffer.Length * 2));
                    pooledBuffer.AsSpan(0, totalRead).CopyTo(newBuffer);
                    ArrayPool<byte>.Shared.Return(pooledBuffer);
                    pooledBuffer = newBuffer;
                }

                var read = await source.ReadAsync(pooledBuffer.AsMemory(totalRead), cancellationToken).ConfigureAwait(false);

                if (read == 0) break;
                totalRead += read;
            }

            if (totalRead == 0) return [];

            var result = GC.AllocateUninitializedArray<byte>(totalRead);
            pooledBuffer.AsSpan(0, totalRead).CopyTo(result);
            return result;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(pooledBuffer);
        }
    }
}