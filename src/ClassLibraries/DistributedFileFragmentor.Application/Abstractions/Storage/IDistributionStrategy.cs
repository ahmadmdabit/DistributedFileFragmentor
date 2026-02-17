namespace DistributedFileFragmentor.Application.Abstractions.Storage;

/// <summary>
/// Defines the contract for a strategy that selects a storage provider for a given chunk.
/// </summary>
public interface IDistributionStrategy
{
    /// <summary>
    /// Selects a storage provider from a list of available providers based on a specific strategy.
    /// </summary>
    /// <param name="chunkIndex">The index of the chunk being distributed.</param>
    /// <param name="providers">A read-only list of available storage providers.</param>
    /// <returns>The selected storage provider for the chunk.</returns>
    IStorageProvider SelectProvider(int chunkIndex, IReadOnlyList<IStorageProvider> providers);
}