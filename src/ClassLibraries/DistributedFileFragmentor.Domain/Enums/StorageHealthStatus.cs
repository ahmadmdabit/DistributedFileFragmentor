namespace DistributedFileFragmentor.Domain.Enums;

/// <summary>
/// Represents the health status of a storage provider.
/// </summary>
public enum StorageHealthStatus
{
    /// <summary>
    /// Storage provider is operating normally.
    /// </summary>
    Healthy = 0,

    /// <summary>
    /// Storage provider is experiencing issues but still operational.
    /// </summary>
    Degraded = 1,

    /// <summary>
    /// Storage provider is unavailable.
    /// </summary>
    Unavailable = 2,
}