namespace DistributedFileFragmentor.Domain.Enums;

/// <summary>
/// Defines the types of storage providers available in the system.
/// </summary>
public enum StorageProviderType
{
    /// <summary>
    /// Represents an unknown storage provider type.
    /// </summary>
    /// <remarks>Use this value when the storage provider type cannot be determined or is not set. This may
    /// indicate an error or an uninitialized state.</remarks>
    Unknown = 0,

    /// <summary>
    /// Represents storage on the local or a network file system.
    /// </summary>
    FileSystem = 1,

    /// <summary>
    /// Represents storage within a database as a BLOB.
    /// </summary>
    Database = 2,
}