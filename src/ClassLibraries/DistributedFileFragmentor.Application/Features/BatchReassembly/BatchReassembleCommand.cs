using Mediator;

namespace DistributedFileFragmentor.Application.Features.BatchReassembly;

/// <summary>
/// Command to reassemble multiple files from their fragments.
/// </summary>
/// <param name="ReassemblyRequests">Collection of file IDs and their output paths.</param>
/// <param name="Progress">Optional progress reporter for tracking batch operation progress.</param>
public sealed record BatchReassembleCommand(
    IEnumerable<(Guid FileId, string OutputPath)> ReassemblyRequests,
    IProgress<int>? Progress = null
) : ICommand;