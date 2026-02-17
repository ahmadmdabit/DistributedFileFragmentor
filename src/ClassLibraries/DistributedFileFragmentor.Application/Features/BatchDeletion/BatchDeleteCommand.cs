using Mediator;

namespace DistributedFileFragmentor.Application.Features.BatchDeletion;

/// <summary>
/// Represents a command to delete a batch of multiple files by their IDs.
/// </summary>
/// <param name="FileIds">A collection of file IDs to be deleted.</param>
/// <param name="Progress">Optional progress reporter for tracking batch operation progress.</param>
public sealed record BatchDeleteCommand(
    IEnumerable<Guid> FileIds,
    IProgress<int>? Progress = null
) : ICommand<BatchDeleteResult>;
