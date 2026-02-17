using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Domain.ValueObjects;

namespace DistributedFileFragmentor.Application.Abstractions.Storage;

/// <summary>
/// Provides storage state information for monitoring and exploration.
/// </summary>
public interface IStorageStateProvider
{
    /// <summary>
    /// Gets the storage provider type.
    /// </summary>
    StorageProviderType ProviderType { get; }

    /// <summary>
    /// Asynchronously retrieves the current state of the storage provider.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A value task that represents the asynchronous operation.
    /// The value task result contains storage state information.
    /// </returns>
    ValueTask<StorageStateInfo> GetStateAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Asynchronously retrieves detailed debug information about stored chunks.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// A value task that represents the asynchronous operation.
    /// The value task result contains debug information.
    /// </returns>
    ValueTask<StorageDebugInfo> GetDebugInfoAsync(CancellationToken cancellationToken = default);
}