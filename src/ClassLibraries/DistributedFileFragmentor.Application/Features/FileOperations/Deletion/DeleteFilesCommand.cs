using Mediator;

namespace DistributedFileFragmentor.Application.Features.FileOperations.Delete;

/// <summary>
/// Command to delete one or more files and their associated chunks.
/// </summary>
/// <param name="FileIds">Collection of file IDs to delete.</param>
/// <param name="Progress">Optional progress reporter.</param>
public sealed record DeleteFilesCommand(
    IReadOnlyList<Guid> FileIds,
    IProgress<int>? Progress = null
) : ICommand<DeleteFilesResult>;