using DistributedFileFragmentor.Domain.ValueObjects;

namespace DistributedFileFragmentor.Application.Abstractions.Hashing;

/// <summary>
/// Defines the contract for a service that computes cryptographic hashes from streams.
/// </summary>
public interface IStreamHasher
{
    /// <summary>
    /// Asynchronously computes the SHA256 hash of a stream's content.
    /// The stream's position will be reset to the beginning after hashing.
    /// </summary>
    /// <param name="stream">The input stream to hash. Must be readable and seekable.</param>
    /// <param name="cancellationToken">A token to cancel the hashing operation.</param>
    /// <returns>
    /// A value task that represents the asynchronous hashing operation.
    /// The value task result contains the computed file hash.
    /// </returns>
    ValueTask<FileHash> ComputeSha256Async(Stream stream, CancellationToken cancellationToken = default);
}