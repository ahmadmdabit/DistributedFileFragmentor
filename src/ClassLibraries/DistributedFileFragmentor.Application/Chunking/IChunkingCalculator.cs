namespace DistributedFileFragmentor.Application.Chunking;

/// <summary>
/// Defines the contract for a service that calculates the optimal chunk size for a given file.
/// </summary>
public interface IChunkingCalculator
{
    /// <summary>
    /// Calculates the optimal chunk size in bytes based on the total file size.
    /// </summary>
    /// <param name="totalFileSize">The total size of the file in bytes.</param>
    /// <returns>The calculated chunk size in bytes.</returns>
    int Calculate(long totalFileSize);
}