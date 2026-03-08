namespace DistributedFileFragmentor.Application.Abstractions.Maintenance;

using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Domain.Enums;

/// <summary>
/// Factory for creating storage providers on-demand with error handling.
/// Enables lazy initialization and fault isolation between providers.
/// </summary>
public interface IStorageProviderFactory
{
    /// <summary>
    /// Attempts to create a storage provider for the specified type.
    /// Returns null if provider initialization fails; error is logged.
    /// </summary>
    /// <remarks>
    /// Synchronous method - provider instantiation is synchronous (constructors don't await).
    /// </remarks>
    /// <param name="providerType">The type of storage provider to create.</param>
    /// <returns>Storage provider instance, or null if initialization failed.</returns>
    IStorageProvider? TryCreateProvider(StorageProviderType providerType);
    
    /// <summary>
    /// Validates that a storage provider can be initialized without actually creating it.
    /// Performs pre-flight checks: directory existence, database connectivity, permissions.
    /// </summary>
    /// <param name="providerType">The type of storage provider to validate.</param>
    /// <param name="cancellationToken">Cancellation token for async validation operations.</param>
    /// <returns>Validation result with success flag and error message if failed.</returns>
    ValueTask<(bool IsValid, string? ErrorMessage)> ValidateProviderAsync(
        StorageProviderType providerType, 
        CancellationToken cancellationToken);
}
