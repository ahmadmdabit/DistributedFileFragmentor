using System.Buffers;
using System.Collections.Concurrent;
using System.Threading.Channels;

using DistributedFileFragmentor.Application.Abstractions.Data;
using DistributedFileFragmentor.Application.Abstractions.Hashing;
using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Application.Chunking;
using DistributedFileFragmentor.Domain.Entities;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Domain.ValueObjects;
using DistributedFileFragmentor.Shared.Common;
using DistributedFileFragmentor.Shared.Common.IO;

using Mediator;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ZLogger;

namespace DistributedFileFragmentor.Application.Features.Fragmentation;

public sealed class FragmentFileHandler : ICommandHandler<FragmentFileCommand, Guid>
{
    private readonly IAppDbContext _dbContext;
    private readonly IStreamHasher _streamHasher;
    private readonly IChunkingCalculator _chunkingCalculator;
    private readonly IDistributionStrategy _distributionStrategy;
    private readonly IReadOnlyList<IStorageProvider> _storageProviders;
    private readonly ILogger<FragmentFileHandler> _logger;

    public const int BufferSize = 4096;

    public FragmentFileHandler(
        IAppDbContext dbContext,
        IStreamHasher streamHasher,
        IChunkingCalculator chunkingCalculator,
        IDistributionStrategy distributionStrategy,
        IReadOnlyList<IStorageProvider> storageProviders,
        ILogger<FragmentFileHandler> logger)
    {
        _dbContext = dbContext;
        _streamHasher = streamHasher;
        _chunkingCalculator = chunkingCalculator;
        _distributionStrategy = distributionStrategy;
        _storageProviders = storageProviders;
        _logger = logger;
    }

    public async ValueTask<Guid> Handle(FragmentFileCommand command, CancellationToken cancellationToken)
    {
        var fileInfo = new FileInfo(command.FilePath);
        if (!fileInfo.Exists)
        {
            throw new FileNotFoundException("The specified file was not found.", command.FilePath);
        }

        if (_storageProviders.Count == 0)
        {
            throw new InvalidOperationException("No storage providers are configured.");
        }

        const FileOptions options = FileOptions.Asynchronous | FileOptions.SequentialScan;

        await using var fileStream = new FileStream(command.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, options);

        var fileHash = await _streamHasher.ComputeSha256Async(fileStream, cancellationToken).ConfigureAwait(false);

        var existingSession = await _dbContext.UploadSessions
            .FirstOrDefaultAsync(s => s.FileHash == fileHash && s.Status == ProcessStatus.Completed, cancellationToken)
            .ConfigureAwait(false);

        if (existingSession is not null)
        {
            var existingFile = await _dbContext.FileMetadata
                .FirstAsync(f => f.Hash == fileHash, cancellationToken)
                .ConfigureAwait(false);
            _logger.ZLogInformation($"File '{fileInfo.Name}' with hash {fileHash.Value} has already been fragmented. Returning existing FileId: {existingFile.Id}");
            return existingFile.Id;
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
        
            // Finalize session status before initial save
            session.Status = ProcessStatus.Completed;
            session.LastUpdatedAtUtc = DateTime.UtcNow;

            // Optimized: Save the parent entities first (Session and FileMetadata)
            // This ensures the records exist before we start batch-inserting related chunks
            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DbUpdateException ex) when (ex.InnerException?.Message?.Contains("IX_FileMetadata_Hash") == true)
            {
                // Race condition: Another parallel operation inserted the same file hash
                // Query for the existing file and return its ID
                var existingFile = await _dbContext.FileMetadata
                    .FirstAsync(f => f.Hash == fileHash, cancellationToken)
                    .ConfigureAwait(false);
                
                _logger.ZLogInformation($"File '{fileInfo.Name}' with hash {fileHash.Value} was concurrently fragmented. Returning existing FileId: {existingFile.Id}");
                
                // Cleanup uploaded chunks since we're using the existing file
                await CleanupChunksAsync(concurrentChunks, CancellationToken.None).ConfigureAwait(false);
                
                return existingFile.Id;
            }

            // Optimized: Bulk collection assignment replaced with explicit batching
            // This prevents the EF Core Change Tracker from bloating for files with 10,000+ chunks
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

            // Final partial batch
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
            _logger.ZLogError(ex, $"Failed to fragment file {command.FilePath}. Rolling back session {session.Id}");

            // Mark session as failed
            session.Status = ProcessStatus.Failed;
            session.LastUpdatedAtUtc = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);

            // Cleanup uploaded chunks (best-effort)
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

                    // Senior Note: ReadAsync may return fewer bytes than requested.
                    // We must loop until the chunk is full or the stream ends.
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
                    bufferOwner.Dispose(); // ← Cleanup on exception
                    throw;
                }

                // If we read less than a full chunk, it means we hit EOF.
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

                        // Use the new ReadOnlyMemoryStream to avoid ToArray() allocation
                        await using var chunkStream = new ReadOnlyMemoryStream(chunkMemory);

                        var provider = _distributionStrategy.SelectProvider(index, _storageProviders);
                        var chunkId = Guid.NewGuid();
                        var storageReference = await provider.UploadChunkAsync(chunkId, chunkStream, cancellationToken).ConfigureAwait(false);

                        // Defensive: ensure position is reset regardless of provider behavior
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

                        // Add to the thread-safe collection instead of the DbContext's collection.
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
                var provider = _storageProviders.First(p => p.ProviderType == chunk.StorageProviderType);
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