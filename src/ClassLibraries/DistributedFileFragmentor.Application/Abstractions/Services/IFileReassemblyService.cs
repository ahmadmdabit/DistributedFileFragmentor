namespace DistributedFileFragmentor.Application.Abstractions.Services;

/// <summary>
/// Service for reassembling fragmented files from chunks.
/// </summary>
public interface IFileReassemblyService
{
    /// <summary>
    /// Reassembles a fragmented file from its chunks.
    /// </summary>
    /// <param name="fileId">The unique identifier of the file metadata.</param>
    /// <param name="outputPath">The full path where the reassembled file will be saved.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    ValueTask ReassembleAsync(Guid fileId, string outputPath, CancellationToken cancellationToken);
}