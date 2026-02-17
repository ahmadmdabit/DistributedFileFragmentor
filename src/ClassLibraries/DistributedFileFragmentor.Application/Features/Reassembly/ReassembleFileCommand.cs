using Mediator;

namespace DistributedFileFragmentor.Application.Features.Reassembly;

/// <summary>
/// Represents a command to reassemble a fragmented file.
/// </summary>
/// <param name="FileId">The unique identifier of the file metadata record.</param>
/// <param name="OutputPath">The full path where the reassembled file will be saved.</param>
public sealed record ReassembleFileCommand(Guid FileId, string OutputPath) : ICommand;