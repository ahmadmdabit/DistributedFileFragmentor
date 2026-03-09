using DistributedFileFragmentor.Application.Features.FileOperations.Delete;
using DistributedFileFragmentor.Application.Features.FileOperations.Fragmentation;
using DistributedFileFragmentor.Application.Features.FileOperations.Reassembly;

namespace DistributedFileFragmentor.Application.Features.FileOperations;

/// <summary>
/// Extension methods for file operation commands and results.
/// </summary>
public static class FileOperationExtensions
{
    /// <summary>
    /// Creates a command to fragment a single file.
    /// </summary>
    public static FragmentFilesCommand ForSingleFile(string filePath)
        => new FragmentFilesCommand([filePath]);

    /// <summary>
    /// Gets the file ID from a single-file fragmentation result.
    /// </summary>
    public static Guid GetSingleFileId(this FragmentFilesResult result)
    {
        if (result.FailedFiles.Count > 0)
        {
            var (path, error) = result.FailedFiles.First();
            throw new InvalidOperationException($"Failed to fragment '{path}': {error}");
        }
        return result.SuccessfulFiles.Single().Value;
    }

    /// <summary>
    /// Creates a command to delete a single file.
    /// </summary>
    public static DeleteFilesCommand ForSingleFile(Guid fileId)
        => new DeleteFilesCommand([fileId]);

    /// <summary>
    /// Creates a command to reassemble a single file.
    /// </summary>
    public static ReassembleFilesCommand ForSingleFile(Guid fileId, string outputPath)
        => new ReassembleFilesCommand([new ReassemblyRequest(fileId, outputPath)]);
}