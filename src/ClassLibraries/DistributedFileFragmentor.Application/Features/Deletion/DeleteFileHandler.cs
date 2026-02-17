using System.Collections.Frozen;

using DistributedFileFragmentor.Application.Abstractions.Data;
using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Shared.Common;

using Mediator;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Features.Deletion;

internal sealed class DeleteFileHandler : ICommandHandler<DeleteFileCommand, DeleteFileResult>
{
    private readonly IAppDbContext _dbContext;
    private readonly FrozenDictionary<StorageProviderType, IStorageProvider> _storageProviders;
    private readonly ILogger<DeleteFileHandler> _logger;

    public DeleteFileHandler(
        IAppDbContext dbContext,
        IEnumerable<IStorageProvider> storageProviders,
        ILogger<DeleteFileHandler> logger)
    {
        _dbContext = dbContext;
        // O(1) lookup for providers (best practice for readonly collections in .NET 9)
        _storageProviders = storageProviders.ToFrozenDictionary(p => p.ProviderType);
        _logger = logger;
    }
    public async ValueTask<DeleteFileResult> Handle(DeleteFileCommand command, CancellationToken cancellationToken)
    {
        // 1. Retrieve file metadata with chunks
        // AsNoTracking: Optimization since we only read data for deletion (no entity modification)
        var fileMetadata = await _dbContext.FileMetadata
            .AsNoTracking()
            .Include(f => f.Chunks)
            .FirstOrDefaultAsync(f => f.Id == command.FileId, cancellationToken)
            .ConfigureAwait(false);

        if (fileMetadata == null)
        {
            // Idempotency: If metadata is already gone, treat as successful deletion
            _logger.ZLogInformation($"File {command.FileId} already deleted or not found");
            return new DeleteFileResult(true, command.FileId, 0, "File already deleted or not found");
        }

        // 2. Delete physical chunks from storage providers in parallel
        var chunksDeleted = 0;
        var deletionErrors = 0;

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = ConcurrencyConfiguration.IOBoundConcurrency,
            CancellationToken = cancellationToken
        };

        await Parallel.ForEachAsync(fileMetadata.Chunks, parallelOptions, async (chunk, ct) =>
        {
            if (_storageProviders.TryGetValue(chunk.StorageProviderType, out var provider))
            {
                try
                {
                    await provider.DeleteChunkAsync(chunk.StorageReference, ct).ConfigureAwait(false);
                    Interlocked.Increment(ref chunksDeleted);
                }
                catch (FileNotFoundException)
                {
                    // IDEMPOTENCY: Chunk already deleted (e.g., from previous partial run)
                    // Treat as success to allow retry completion
                    _logger.ZLogDebug($"Chunk {chunk.Id} already deleted from storage");
                    Interlocked.Increment(ref chunksDeleted);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.ZLogWarning(ex, $"Failed to delete chunk {chunk.Id} from provider {chunk.StorageProviderType}");
                    Interlocked.Increment(ref deletionErrors);
                }
            }
            else
            {
                _logger.ZLogWarning($"Provider {chunk.StorageProviderType} not found for chunk {chunk.Id}");
                Interlocked.Increment(ref deletionErrors);
            }
        }).ConfigureAwait(false);

        // 3. Delete metadata only if all chunks were successfully deleted (or already missing)
        if (deletionErrors > 0)
        {
            var errorMessage = $"Failed to delete {deletionErrors} out of {fileMetadata.Chunks.Count} chunks. Metadata preserved to allow retry.";
            _logger.ZLogError($"Partial deletion failure for file {command.FileId}: {errorMessage}");
            return new DeleteFileResult(false, command.FileId, chunksDeleted, errorMessage);
        }

        // 4. Delete metadata using standard EF Core pattern
        // Note: We must re-attach since we used AsNoTracking()
        // EF Core will handle cascade delete of ChunkMetadata via configured DeleteBehavior.Cascade
        var fileToDelete = new Domain.Entities.FileMetadata { Id = command.FileId };
        _dbContext.FileMetadata.Attach(fileToDelete);
        _dbContext.FileMetadata.Remove(fileToDelete);
        await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.ZLogInformation($"Deleted file {command.FileId} with {chunksDeleted} chunks");

        return new DeleteFileResult(true, command.FileId, chunksDeleted);
    }
}