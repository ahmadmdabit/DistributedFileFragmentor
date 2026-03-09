using DistributedFileFragmentor.Application.Features.FileOperations.Delete;

namespace DistributedFileFragmentor.Application.Abstractions.Services;

/// <summary>
/// Service for deleting files and their associated chunks.
/// </summary>
public interface IFileDeletionService
{
    /// <summary>
    /// Deletes a file and all its associated chunks from storage.
    /// </summary>
    /// <param name="fileId">The unique identifier of the file to delete.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result containing deletion metrics.</returns>
    ValueTask<DeleteFileResult> DeleteAsync(Guid fileId, CancellationToken cancellationToken);
}