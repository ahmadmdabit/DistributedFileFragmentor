namespace DistributedFileFragmentor.Domain.ValueObjects;

/// <summary>
/// Represents a SHA256 file hash in a strongly-typed manner.
/// This is a value object, immutable and compared by its value.
/// </summary>
/// <param name="Value">The string representation of the SHA256 hash.</param>
public readonly record struct FileHash(string Value);