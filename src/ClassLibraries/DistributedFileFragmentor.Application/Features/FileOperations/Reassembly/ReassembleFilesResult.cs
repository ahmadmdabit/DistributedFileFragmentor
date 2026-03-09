namespace DistributedFileFragmentor.Application.Features.FileOperations.Reassembly;

/// <summary>
/// Result of reassembling one or more files.
/// </summary>
/// <param name="TotalFiles">Total number of files requested for reassembly.</param>
/// <param name="SuccessCount">Number of files successfully reassembled.</param>
/// <param name="FailureCount">Number of files that failed to reassemble.</param>
/// <param name="FailedFiles">Dictionary mapping file IDs to error messages.</param>
public sealed record ReassembleFilesResult(
    int TotalFiles,
    int SuccessCount,
    int FailureCount,
    IReadOnlyDictionary<Guid, string> FailedFiles
);