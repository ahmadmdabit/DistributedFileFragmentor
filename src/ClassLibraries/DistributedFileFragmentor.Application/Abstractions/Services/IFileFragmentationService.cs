namespace DistributedFileFragmentor.Application.Abstractions.Services;

/// <summary>
/// Service for fragmenting files into chunks and storing them across providers.
/// </summary>
public interface IFileFragmentationService
{
    /// <summary>
    /// Fragments a single file into chunks and stores them.
    /// </summary>
    /// <param name="filePath">Full path to the file to fragment.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The unique file ID assigned to the fragmented file.</returns>
    ValueTask<Guid> FragmentAsync(string filePath, CancellationToken cancellationToken);
}