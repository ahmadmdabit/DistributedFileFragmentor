namespace DistributedFileFragmentor.Application.Features.FileOperations.Delete;

/// <summary>
/// Result of a single file deletion operation.
/// Used by IFileDeletionService to return per-file deletion metrics.
/// </summary>
/// <param name="Success">Indicates whether the deletion was successful.</param>
/// <param name="FileId">The file ID that was deleted.</param>
/// <param name="ChunksDeleted">Number of chunks deleted across all providers.</param>
/// <param name="ErrorMessage">Error message if deletion failed.</param>
public sealed record DeleteFileResult(
    bool Success,
    Guid FileId,
    int ChunksDeleted,
    string? ErrorMessage = null);