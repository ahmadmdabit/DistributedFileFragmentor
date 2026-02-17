using Mediator;

namespace DistributedFileFragmentor.Application.Features.Deletion;

/// <summary>
/// Command to delete a file and all its associated chunks from storage.
/// </summary>
/// <param name="FileId">The unique identifier of the file to delete.</param>
public sealed record DeleteFileCommand(Guid FileId) : ICommand<DeleteFileResult>;
