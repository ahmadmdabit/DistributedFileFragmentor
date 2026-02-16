namespace DistributedFileFragmentor.Domain.Enums;

/// <summary>
/// Defines the types of storage providers available in the system.
/// </summary>
public enum StorageProviderType
{
    /// <summary>
    /// Represents storage on the local or a network file system.
    /// </summary>
    FileSystem,

    /// <summary>
    /// Represents storage within a database as a BLOB.
    /// </summary>
    Database
}