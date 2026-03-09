using Mediator;

namespace DistributedFileFragmentor.Application.Features.FileOperations.Fragmentation;

/// <summary>
/// Command to fragment one or more files into chunks.
/// </summary>
/// <param name="FilePaths">Collection of file paths to fragment.</param>
/// <param name="Progress">Optional progress reporter.</param>
public sealed record FragmentFilesCommand(
    IReadOnlyList<string> FilePaths,
    IProgress<int>? Progress = null
) : ICommand<FragmentFilesResult>;