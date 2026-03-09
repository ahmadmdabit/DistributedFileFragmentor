using System.Collections.Frozen;

using DistributedFileFragmentor.Application.Abstractions.Data;
using DistributedFileFragmentor.Application.Abstractions.Services;
using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Application.Features.FileOperations.Delete;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Shared.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Services;

/// <summary>
/// Implementation of file deletion service.
/// Contains business logic extracted from DeleteFileHandler.
/// </summary>
internal sealed class FileDeletionService : IFileDeletionService
{
    private readonly IAppDbContext _dbContext;
    private readonly FrozenDictionary<StorageProviderType, IStorageProvider> _storageProviders;
    private readonly ILogger<FileDeletionService> _logger;

    public FileDeletionService(
        IAppDbContext dbContext,
        FrozenDictionary<StorageProviderType, IStorageProvider> storageProviders,
        ILogger<FileDeletionService> logger)
    {
        _dbContext = dbContext;
        _storageProviders = storageProviders;
        _logger = logger;
    }

    public async ValueTask<DeleteFileResult> DeleteAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var fileMetadata = await _dbContext.FileMetadata
            .AsNoTracking()
            .Include(f => f.Chunks)
            .FirstOrDefaultAsync(f => f.Id == fileId, cancellationToken)
            .ConfigureAwait(false);

        if (fileMetadata == null)
        {
            _logger.ZLogInformation($"File {fileId} already deleted or not found");
            return new DeleteFileResult(true, fileId, 0, "File already deleted or not found");
        }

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

        if (deletionErrors > 0)
        {
            var errorMessage = $"Failed to delete {deletionErrors} out of {fileMetadata.Chunks.Count} chunks. Metadata preserved to allow retry.";
            _logger.ZLogError($"Partial deletion failure for file {fileId}: {errorMessage}");
            return new DeleteFileResult(false, fileId, chunksDeleted, errorMessage);
        }

        var fileToDelete = new Domain.Entities.FileMetadata { Id = fileId };
        _dbContext.FileMetadata.Attach(fileToDelete);
        _dbContext.FileMetadata.Remove(fileToDelete);
        await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.ZLogInformation($"Deleted file {fileId} with {chunksDeleted} chunks");

        return new DeleteFileResult(true, fileId, chunksDeleted);
    }
}