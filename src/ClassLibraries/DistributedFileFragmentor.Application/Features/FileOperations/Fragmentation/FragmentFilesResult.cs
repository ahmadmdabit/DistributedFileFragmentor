namespace DistributedFileFragmentor.Application.Features.FileOperations.Fragmentation;

/// <summary>
/// Result of fragmenting one or more files.
/// </summary>
/// <param name="SuccessfulFiles">Dictionary mapping file paths to assigned file IDs.</param>
/// <param name="FailedFiles">Dictionary mapping file paths to error messages.</param>
public sealed record FragmentFilesResult(
    IReadOnlyDictionary<string, Guid> SuccessfulFiles,
    IReadOnlyDictionary<string, string> FailedFiles
);