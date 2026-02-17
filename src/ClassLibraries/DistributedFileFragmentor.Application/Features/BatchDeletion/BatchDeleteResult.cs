namespace DistributedFileFragmentor.Application.Features.BatchDeletion;

/// <summary>
/// Result of a batch file deletion operation.
/// </summary>
/// <param name="TotalFiles">Total number of files requested for deletion.</param>
/// <param name="SuccessCount">Number of files successfully deleted.</param>
/// <param name="FailureCount">Number of files that failed to delete.</param>
/// <param name="TotalChunksDeleted">Total number of chunks deleted across all files.</param>
public sealed record BatchDeleteResult(
    int TotalFiles,
    int SuccessCount,
    int FailureCount,
    int TotalChunksDeleted);
