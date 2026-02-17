using DistributedFileFragmentor.Domain.Entities;

using Microsoft.EntityFrameworkCore;

namespace DistributedFileFragmentor.Application.Abstractions.Data;

/// <summary>
/// Defines the contract for the application's database context,
/// abstracting the underlying data persistence technology (EF Core).
/// This interface represents the Unit of Work pattern.
/// </summary>
public interface IAppDbContext
{
    /// <summary>
    /// Gets the set of ChunkMetadata entities.
    /// </summary>
    DbSet<ChunkMetadata> ChunkMetadata { get; }

    /// <summary>
    /// Gets the set of FileMetadata entities.
    /// </summary>
    DbSet<FileMetadata> FileMetadata { get; }

    /// <summary>
    /// Gets the set of UploadSession entities.
    /// </summary>
    DbSet<UploadSession> UploadSessions { get; }

    /// <summary>
    /// Gets the database operations interface for executing raw SQL commands and queries.
    /// </summary>
    IDatabaseOperations DatabaseOperations { get; }

    /// <summary>
    /// Asynchronously saves all changes made in this context to the underlying database.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the save operation.</param>
    /// <returns>A task that represents the asynchronous save operation. The task result contains the number of state entries written to the database.</returns>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}