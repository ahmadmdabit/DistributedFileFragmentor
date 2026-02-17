using DistributedFileFragmentor.Application.Abstractions.Storage;

namespace DistributedFileFragmentor.Infrastructure.Storage.Strategies;

public class RoundRobinDistributionStrategy : IDistributionStrategy
{
    public IStorageProvider SelectProvider(int chunkIndex, IReadOnlyList<IStorageProvider> providers)
    {
        if (providers == null || providers.Count == 0)
        {
            throw new ArgumentException("At least one storage provider is required.", nameof(providers));
        }

        var providerIndex = chunkIndex % providers.Count;
        return providers[providerIndex];
    }
}