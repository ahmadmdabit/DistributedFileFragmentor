namespace DistributedFileFragmentor.Application.Features.BatchFragmentation;

/// <summary>
/// Represents the result of a batch fragmentation operation.
/// </summary>
/// <param name="SuccessfulFiles">Dictionary mapping file paths to their assigned FileIds.</param>
/// <param name="FailedFiles">Dictionary mapping file paths to their error messages.</param>
public sealed record BatchFragmentResult(
    IReadOnlyDictionary<string, Guid> SuccessfulFiles,
    IReadOnlyDictionary<string, string> FailedFiles
);
