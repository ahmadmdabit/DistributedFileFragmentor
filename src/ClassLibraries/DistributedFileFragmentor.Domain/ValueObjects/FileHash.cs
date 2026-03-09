namespace DistributedFileFragmentor.Domain.ValueObjects;

/// <summary>
/// Represents a SHA256 file hash in a strongly-typed manner.
/// This is a value object, immutable and compared by its value.
/// Validates that the hash is a 64-character lowercase hexadecimal string.
/// </summary>
public readonly record struct FileHash
{
    public string Value { get; }

    public FileHash(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (value.Length != 64 || value.Any(c => c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f'))))
            throw new ArgumentException(
                "Value must be a 64-character lowercase hexadecimal SHA-256 string.", nameof(value));
        Value = value;
    }
}