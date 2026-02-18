using DistributedFileFragmentor.Domain.Enums;

namespace DistributedFileFragmentor.Application.Features.StorageExploration;

/// <summary>
/// Represents metadata for a file in storage exploration results.
/// </summary>
/// <param name="FileId">The unique identifier for the file (GUID) used for reassembly operations.</param>
/// <param name="FileName">The original filename.</param>
/// <param name="FileHash">The SHA256 hash of the file.</param>
/// <param name="OriginalSize">The original file size in bytes.</param>
/// <param name="TotalChunks">Total number of chunks for this file.</param>
/// <param name="ProviderDistribution">Dictionary mapping provider types to chunk counts for this file.</param>
public record FileMetadataInfo(
    Guid FileId,
    string FileName,
    string FileHash,
    long OriginalSize,
    int TotalChunks,
    IReadOnlyDictionary<StorageProviderType, int> ProviderDistribution);