namespace DistributedFileFragmentor.Application.Abstractions.Maintenance;

/// <summary>
/// <para>Defines the contract for storage-specific cleanup operations.</para>
/// <para>
/// ARCHITECTURAL RATIONALE:
/// This interface enables the Application layer (CleanupOrphanedChunksHandler) to delegate
/// storage cleanup to the Infrastructure layer while maintaining Clean Architecture principles:
/// </para>
/// <para>
/// 1. ENCAPSULATION: Storage implementation details (ChunkBlob, file paths) are internal to Infrastructure
/// 2. SEPARATION OF CONCERNS: Infrastructure owns storage format details
/// 3. DEPENDENCY INVERSION: Application depends on abstraction (ICleanupService), not implementation
/// 4. MULTI-PRESENTATION SUPPORT: Application layer CQRS command reusable across CLI, Web API, Background Services
/// </para>
/// <para>
/// USAGE:
/// - Application layer injects ICleanupService
/// - Calls Count methods for dry-run mode
/// - Calls Cleanup methods for actual cleanup
/// - Infrastructure layer provides implementation with direct storage access
/// </para>
/// </summary>
public interface ICleanupService
{
    /// <summary>
    /// Counts orphaned blobs in the database (blobs with no corresponding ChunkMetadata).
    /// Used for dry-run mode to preview cleanup impact.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>Number of orphaned blobs found.</returns>
    ValueTask<int> CountOrphanedBlobsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Deletes orphaned blobs from the database (blobs with no corresponding ChunkMetadata).
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>Number of blobs deleted.</returns>
    ValueTask<int> CleanupOrphanedBlobsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Counts orphaned chunk files in the filesystem (files with no corresponding ChunkMetadata).
    /// Used for dry-run mode to preview cleanup impact.
    /// </summary>
    /// <param name="progress">Optional progress reporter for long-running operations.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>Number of orphaned files found.</returns>
    ValueTask<int> CountOrphanedFilesAsync(IProgress<int>? progress, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes orphaned chunk files from the filesystem (files with no corresponding ChunkMetadata).
    /// </summary>
    /// <param name="progress">Optional progress reporter for long-running operations.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>Tuple containing (Deleted: number of files successfully deleted, Failed: number of files that failed to delete).</returns>
    ValueTask<(int Deleted, int Failed)> CleanupOrphanedFilesAsync(IProgress<int>? progress, CancellationToken cancellationToken);
}
