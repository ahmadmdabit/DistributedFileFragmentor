using System.Security.Cryptography;

using DistributedFileFragmentor.Application.Abstractions.Hashing;
using DistributedFileFragmentor.Domain.ValueObjects;

namespace DistributedFileFragmentor.Infrastructure.Hashing;

public class Sha256StreamHasher : IStreamHasher
{
    public async ValueTask<FileHash> ComputeSha256Async(Stream stream, CancellationToken cancellationToken = default)
    {
        if (!stream.CanRead)
            throw new ArgumentException("Stream must be readable.", nameof(stream));
        if (!stream.CanSeek)
            throw new ArgumentException("Stream must be seekable.", nameof(stream));

        stream.Position = 0;
        var hashBytes = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        stream.Position = 0;

        var hashString = Convert.ToHexString(hashBytes).ToLowerInvariant();
        return new FileHash(hashString); // TODO: Discover the tradeoffs of storing the hash as a string vs. byte array, against the project’s established practices, patterns, rules, and requirements.
    }
}