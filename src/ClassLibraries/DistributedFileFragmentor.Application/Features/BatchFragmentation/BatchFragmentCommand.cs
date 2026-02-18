using Mediator;

namespace DistributedFileFragmentor.Application.Features.BatchFragmentation;

/// <summary>
/// Represents a command to fragment a batch of multiple files.
/// </summary>
/// <param name="FilePaths">A collection of full file paths to be fragmented.</param>
/// <param name="Progress">Optional progress reporter for tracking batch operation progress.</param>
public sealed record BatchFragmentCommand(
    IEnumerable<string> FilePaths,
    IProgress<int>? Progress = null
) : ICommand<BatchFragmentResult>;