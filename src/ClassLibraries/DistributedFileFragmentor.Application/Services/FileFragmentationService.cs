using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Threading.Channels;

using DistributedFileFragmentor.Application.Abstractions.Data;
using DistributedFileFragmentor.Application.Abstractions.Hashing;
using DistributedFileFragmentor.Application.Abstractions.Services;
using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Application.Chunking;
using DistributedFileFragmentor.Domain.Entities;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Shared.Common;
using DistributedFileFragmentor.Shared.Common.IO;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Services;

/// <summary>
/// Implementation of file fragmentation service.
/// Contains business logic extracted from FragmentFileHandler.
/// </summary>
internal sealed class FileFragmentationService : IFileFragmentationService
{
    private readonly IAppDbContext _dbContext;
    private readonly IStreamHasher _streamHasher;
    private readonly IChunkingCalculator _chunkingCalculator;
    private readonly IDistributionStrategy _distributionStrategy;
    private readonly FrozenDictionary<StorageProviderType, IStorageProvider> _storageProviders;
    private readonly IReadOnlyList<IStorageProvider> _storageProviderValues;
    private readonly ILogger<FileFragmentationService> _logger;

    private const int BufferSize = 4096;

    public FileFragmentationService(
        IAppDbContext dbContext,
        IStreamHasher streamHasher,
        IChunkingCalculator chunkingCalculator,
        IDistributionStrategy distributionStrategy,
        FrozenDictionary<StorageProviderType, IStorageProvider> storageProviders,
        ILogger<FileFragmentationService> logger)
    {
        _dbContext = dbContext;
        _streamHasher = streamHasher;
        _chunkingCalculator = chunkingCalculator;
        _distributionStrategy = distributionStrategy;
        _storageProviders = storageProviders;
        _storageProviderValues = [.. storageProviders.Values];
        _logger = logger;
    }

    public async ValueTask<Guid> FragmentAsync(string filePath, CancellationToken cancellationToken)
    {
        var fileInfo = new FileInfo(filePath);
        if (!fileInfo.Exists)
        {
            throw new FileNotFoundException("The specified file was not found.", filePath);
        }

        if (_storageProviderValues.Count == 0)
        {
            throw new InvalidOperationException("No storage providers are configured.");
        }

        const FileOptions options = FileOptions.Asynchronous | FileOptions.SequentialScan;

        await using var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, options);

        var fileHash = await _streamHasher.ComputeSha256Async(fileStream, cancellationToken).ConfigureAwait(false);

        var existingSession = await _dbContext.UploadSessions
            .FirstOrDefaultAsync(s => s.FileHash == fileHash && s.Status == ProcessStatus.Completed, cancellationToken)
            .ConfigureAwait(false);

        if (existingSession is not null)
        {
            var existingFile = await _dbContext.FileMetadata
                .FirstOrDefaultAsync(f => f.Hash == fileHash, cancellationToken)
                .ConfigureAwait(false);
            
            if (existingFile is not null)
            {
                _logger.ZLogInformation($"File '{fileInfo.Name}' with hash {fileHash.Value} has already been fragmented. Returning existing FileId: {existingFile.Id}");
                return existingFile.Id;
            }
            
            _logger.ZLogWarning($"Found orphaned upload session for hash {fileHash.Value} without FileMetadata. Deleting orphaned session.");
            _dbContext.UploadSessions.Remove(existingSession);
            await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var concurrentChunks = new ConcurrentQueue<ChunkMetadata>();

        UploadSession session = new UploadSession
        {
            Id = Guid.NewGuid(),
            FileHash = fileHash,
            Status = ProcessStatus.Processing,
            CreatedAtUtc = DateTime.UtcNow,
            LastUpdatedAtUtc = DateTime.UtcNow
        };

        try
        {
            _dbContext.UploadSessions.Add(session);

            var chunkSize = _chunkingCalculator.Calculate(fileInfo.Length);
            var totalChunks = (int)Math.Ceiling((double)fileInfo.Length / chunkSize);

            var fileMetadata = new FileMetadata
            {
                Id = Guid.NewGuid(),
                OriginalFileName = fileInfo.Name,
                OriginalFileSize = fileInfo.Length,
                Hash = fileHash,
                TotalChunks = totalChunks,
                CreatedAtUtc = DateTime.UtcNow
            };
            _dbContext.FileMetadata.Add(fileMetadata);

            var channel = Channel.CreateBounded<(IMemoryOwner<byte> Buffer, int Length, int Index)>(
                new BoundedChannelOptions(ConcurrencyConfiguration.IOBoundConcurrency) { FullMode = BoundedChannelFullMode.Wait });

            var producerTask = ProduceChunksAsync(fileStream, chunkSize, channel.Writer, cancellationToken);
            var consumerTask = ConsumeChunksAsync(fileMetadata.Id, concurrentChunks, channel.Reader, cancellationToken);

            await Task.WhenAll(producerTask, consumerTask).ConfigureAwait(false);

            session.Status = ProcessStatus.Completed;
            session.LastUpdatedAtUtc = DateTime.UtcNow;

            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DbUpdateException ex) when (ex.InnerException?.Message?.Contains("IX_FileMetadata_Hash") == true)
            {
                var existingFile = await _dbContext.FileMetadata
                    .FirstAsync(f => f.Hash == fileHash, cancellationToken)
                    .ConfigureAwait(false);

                _logger.ZLogInformation($"File '{fileInfo.Name}' with hash {fileHash.Value} was concurrently fragmented. Returning existing FileId: {existingFile.Id}");

                await CleanupChunksAsync(concurrentChunks, CancellationToken.None).ConfigureAwait(false);

                return existingFile.Id;
            }

            const int batchSize = 1000;
            var batch = new List<ChunkMetadata>(batchSize);

            while (concurrentChunks.TryDequeue(out var chunk))
            {
                batch.Add(chunk);

                if (batch.Count >= batchSize)
                {
                    _dbContext.ChunkMetadata.AddRange(batch);
                    await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    batch.Clear();
                }
            }

            if (batch.Count > 0)
            {
                _dbContext.ChunkMetadata.AddRange(batch);
                await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            _logger.ZLogInformation($"Successfully fragmented file '{fileInfo.Name}' into {totalChunks} chunks. FileId: {fileMetadata.Id}");

            return fileMetadata.Id;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"Failed to fragment file {filePath}. Rolling back session {session.Id}");

            session.Status = ProcessStatus.Failed;
            session.LastUpdatedAtUtc = DateTime.UtcNow;

            try
            {
                await _dbContext.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception sessionEx)
            {
                _logger.ZLogError(sessionEx, $"Failed to mark session {session.Id} as Failed. Original error preserved.");
            }

            await CleanupChunksAsync(concurrentChunks, CancellationToken.None).ConfigureAwait(false);

            throw;
        }
    }

    private async Task ProduceChunksAsync(
        Stream fileStream,
        int chunkSize,
        ChannelWriter<(IMemoryOwner<byte> Buffer, int Length, int Index)> writer,
        CancellationToken cancellationToken)
    {
        try
        {
            for (var i = 0; ; i++)
            {
                var bufferOwner = MemoryPool<byte>.Shared.Rent(chunkSize);
                int totalBytesRead = 0;
                try
                {
                    var memory = bufferOwner.Memory[..chunkSize];

                    while (totalBytesRead < chunkSize)
                    {
                        var bytesRead = await fileStream.ReadAsync(memory[totalBytesRead..], cancellationToken).ConfigureAwait(false);
                        if (bytesRead == 0) break;
                        totalBytesRead += bytesRead;
                    }

                    if (totalBytesRead == 0)
                    {
                        bufferOwner.Dispose();
                        break;
                    }

                    await writer.WriteAsync((bufferOwner, totalBytesRead, i), cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    bufferOwner.Dispose();
                    throw;
                }

                if (totalBytesRead < chunkSize) break;
            }
        }
        finally
        {
            writer.Complete();
        }
    }

    private async Task ConsumeChunksAsync(
        Guid fileMetadataId,
        ConcurrentQueue<ChunkMetadata> concurrentChunks,
        ChannelReader<(IMemoryOwner<byte> Buffer, int Length, int Index)> reader,
        CancellationToken cancellationToken)
    {
        var consumerTasks = Enumerable.Range(0, ConcurrencyConfiguration.IOBoundConcurrency)
            .Select(_ => Task.Run(async () =>
            {
                await foreach (var (bufferOwner, length, index) in reader.ReadAllAsync(cancellationToken))
                {
                    using (bufferOwner)
                    {
                        var chunkMemory = bufferOwner.Memory[..length];

                        await using var chunkStream = new ReadOnlyMemoryStream(chunkMemory);

                        var provider = _distributionStrategy.SelectProvider(index, _storageProviderValues);
                        var chunkId = Guid.NewGuid();
                        var storageReference = await provider.UploadChunkAsync(chunkId, chunkStream, cancellationToken).ConfigureAwait(false);

                        if (chunkStream.CanSeek)
                        {
                            chunkStream.Position = 0;
                        }
                        else
                        {
                            throw new InvalidOperationException("Stream must be seekable for hash verification.");
                        }

                        var chunkHash = await _streamHasher.ComputeSha256Async(chunkStream, cancellationToken).ConfigureAwait(false);

                        var chunkMetadata = new ChunkMetadata
                        {
                            Id = chunkId,
                            FileMetadataId = fileMetadataId,
                            ChunkIndex = index,
                            Size = length,
                            Hash = chunkHash,
                            StorageProviderType = provider.ProviderType,
                            StorageReference = storageReference
                        };

                        concurrentChunks.Enqueue(chunkMetadata);
                    }
                }
            }, cancellationToken));

        await Task.WhenAll(consumerTasks).ConfigureAwait(false);
    }

    private async Task CleanupChunksAsync(IEnumerable<ChunkMetadata> chunks, CancellationToken cancellationToken)
    {
        var tasks = chunks.Select(async chunk =>
        {
            try
            {
                var provider = _storageProviders[chunk.StorageProviderType];
                await provider.DeleteChunkAsync(chunk.StorageReference, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"Failed to cleanup chunk {chunk.Id}");
            }
        });

        await Task.WhenAll(tasks);
    }
}