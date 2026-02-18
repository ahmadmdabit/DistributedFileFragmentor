using DistributedFileFragmentor.Domain.Enums;

using Mediator;

namespace DistributedFileFragmentor.Application.Features.StorageExploration;

/// <summary>
/// Query to retrieve the current state of storage providers.
/// </summary>
/// <param name="ProviderType">Optional filter to retrieve state for a specific provider. If unknown, retrieves state for all providers.</param>
public record GetStorageStateQuery(StorageProviderType ProviderType = StorageProviderType.Unknown) : IQuery<StorageExplorationResult>;