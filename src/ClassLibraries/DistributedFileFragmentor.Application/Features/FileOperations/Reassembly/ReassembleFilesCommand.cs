using Mediator;

namespace DistributedFileFragmentor.Application.Features.FileOperations.Reassembly;

/// <summary>
/// Command to reassemble one or more fragmented files.
/// </summary>
/// <param name="ReassemblyRequests">Collection of file IDs and output paths.</param>
/// <param name="Progress">Optional progress reporter.</param>
public sealed record ReassembleFilesCommand(
    IReadOnlyList<ReassemblyRequest> ReassemblyRequests,
    IProgress<int>? Progress = null
) : ICommand<ReassembleFilesResult>;