namespace DistributedFileFragmentor.Application.Features.FileOperations.Delete;

/// <summary>
/// Result of deleting one or more files.
/// </summary>
/// <param name="TotalFiles">Total number of files requested for deletion.</param>
/// <param name="SuccessCount">Number of files successfully deleted.</param>
/// <param name="FailureCount">Number of files that failed to delete.</param>
/// <param name="TotalChunksDeleted">Total number of chunks deleted across all files.</param>
/// <param name="FailedFiles">Dictionary mapping file IDs to error messages.</param>
public sealed record DeleteFilesResult(
    int TotalFiles,
    int SuccessCount,
    int FailureCount,
    int TotalChunksDeleted,
    IReadOnlyDictionary<Guid, string> FailedFiles
);