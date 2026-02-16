namespace DistributedFileFragmentor.Domain.ValueObjects;

/// <summary>
/// Represents an opaque reference to a chunk's location within a storage provider.
/// This is a value object, immutable and compared by its value.
/// </summary>
/// <param name="Value">The storage-specific locator (e.g., file path, database ID).</param>
public readonly record struct StorageReference(string Value);