using System.Runtime.CompilerServices;
using System.Security.Cryptography;

using DistributedFileFragmentor.Application.Abstractions.Hashing;
using DistributedFileFragmentor.Domain.ValueObjects;

namespace DistributedFileFragmentor.Infrastructure.Hashing;

/// <summary>
/// Provides a high-performance SHA-256 hashing implementation for <see cref="Stream"/> instances.
/// <para>
/// Optimized for .NET 9:
/// <list type="bullet">
/// <item>
/// Uses zero-allocation <see cref="SHA256.HashData(ReadOnlySpan{byte}, Span{byte})"/>
/// when the stream is a <see cref="MemoryStream"/> with an accessible buffer.
/// </item>
/// <item>
/// Avoids async state machine allocation on the synchronous fast-path.
/// </item>
/// <item>
/// Produces a lowercase hexadecimal string using <see cref="string.Create(int, object?, System.Buffers.SpanAction{char, object?})"/>
/// to ensure a single string allocation.
/// </item>
/// <item>
/// Falls back to <see cref="SHA256.HashDataAsync(Stream, CancellationToken)"/> for non-memory streams.
/// </item>
/// </list>
/// </para>
/// <para>
/// Thread-safety: This type is stateless and thread-safe. The provided <see cref="Stream"/> instance must not be accessed concurrently.
/// </para>
/// </summary>
public sealed class Sha256StreamHasher : IStreamHasher
{
    private const int Sha256Size = 32;

    /// <summary>
    /// Computes the SHA-256 hash of the provided <paramref name="stream"/> and returns
    /// the result as a lowercase hexadecimal <see cref="FileHash"/>.
    /// </summary>
    /// <param name="stream">
    /// The readable and seekable stream to hash. The stream position will be reset to zero
    /// before and after hashing.
    /// </param>
    /// <param name="cancellationToken">
    /// A token used to cancel the asynchronous hashing operation when required.
    /// </param>
    /// <returns>
    /// A <see cref="ValueTask{TResult}"/> containing the computed <see cref="FileHash"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown if <paramref name="stream"/> is <c>null</c>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown if the stream is not readable or not seekable.
    /// </exception>
    public ValueTask<FileHash> ComputeSha256Async(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (!stream.CanRead)
            throw new ArgumentException("Stream must be readable.", nameof(stream));

        if (!stream.CanSeek)
            throw new ArgumentException("Stream must be seekable.", nameof(stream));

        stream.Position = 0;

        // FAST PATH: MemoryStream with exposed internal buffer (zero-copy, zero heap for hash bytes)
        if (stream is MemoryStream ms && ms.TryGetBuffer(out var buffer))
        {
            ReadOnlySpan<byte> input = buffer.AsSpan((int)ms.Position, (int)(ms.Length - ms.Position));

            Span<byte> hash = stackalloc byte[Sha256Size];
            SHA256.HashData(input, hash);

            string hex = ToLowerHex(hash);

            stream.Position = 0;
            return ValueTask.FromResult(new FileHash(hex));
        }

        // SLOW PATH: Any other stream type (FileStream, NetworkStream, etc.)
        return ComputeSlowPathAsync(stream, cancellationToken);
    }

    private static async ValueTask<FileHash> ComputeSlowPathAsync(Stream stream, CancellationToken cancellationToken)
    {
        byte[] hashBytes = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);

        string hex = ToLowerHex(hashBytes);

        stream.Position = 0;
        return new FileHash(hex);
    }

    /// <summary>
    /// Converts the supplied SHA-256 byte span into a lowercase hexadecimal string
    /// using a single managed allocation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string ToLowerHex(ReadOnlySpan<byte> bytes)
    {
        const string HexAlphabet = "0123456789abcdef";

        return string.Create(
            bytes.Length * 2,
            bytes,
            static (span, source) =>
            {
                for (int i = 0; i < source.Length; i++)
                {
                    byte b = source[i];
                    span[i * 2] = HexAlphabet[b >> 4];
                    span[i * 2 + 1] = HexAlphabet[b & 0xF];
                }
            });
    }
}