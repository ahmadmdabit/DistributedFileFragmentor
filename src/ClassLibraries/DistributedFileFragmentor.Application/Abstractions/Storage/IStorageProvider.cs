using DistributedFileFragmentor.Domain.ValueObjects;

namespace DistributedFileFragmentor.Application.Abstractions.Storage;

/// <summary>
/// Defines the contract for a storage provider capable of storing and retrieving file chunks.
/// Includes state monitoring capabilities for storage exploration.
/// </summary>
public interface IStorageProvider : IStorageStateProvider
{
    /// <summary>
    /// Asynchronously uploads a chunk's data to the storage medium.
    /// </summary>
    /// <param name="chunkId">The unique identifier of the chunk.</param>
    /// <param name="data">The stream containing the chunk's binary data.</param>
    /// <param name="cancellationToken">A token to cancel the upload operation.</param>
    /// <returns>
    /// A value task that represents the asynchronous upload operation.
    /// The value task result contains an opaque storage reference (e.g., file path, database ID)
    /// that can be used to retrieve the chunk later.
    /// </returns>
    ValueTask<StorageReference> UploadChunkAsync(Guid chunkId, Stream data, CancellationToken cancellationToken = default);

    /// <summary>
    /// Asynchronously downloads a chunk's data from the storage medium.
    /// </summary>
    /// <param name="storageReference">The opaque storage reference obtained during upload.</param>
    /// <param name="cancellationToken">A token to cancel the download operation.</param>
    /// <returns>
    /// A value task that represents the asynchronous download operation.
    /// The value task result contains a readable stream of the chunk's binary data.
    /// The caller is responsible for disposing the stream.
    /// </returns>
    ValueTask<Stream> DownloadChunkAsync(StorageReference storageReference, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a chunk from storage.
    /// </summary>
    /// <param name="storageReference">The storage reference identifying the chunk.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    ValueTask DeleteChunkAsync(StorageReference storageReference, CancellationToken cancellationToken = default);
}