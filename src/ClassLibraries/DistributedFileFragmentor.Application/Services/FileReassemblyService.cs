using System.Collections.Frozen;
using System.Threading.Channels;

using DistributedFileFragmentor.Application.Abstractions.Data;
using DistributedFileFragmentor.Application.Abstractions.Hashing;
using DistributedFileFragmentor.Application.Abstractions.Services;
using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Domain.Entities;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Domain.ValueObjects;
using DistributedFileFragmentor.Shared.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Services;

/// <summary>
/// Implementation of file reassembly service.
/// Contains business logic extracted from ReassembleFileHandler.
/// </summary>
internal sealed class FileReassemblyService : IFileReassemblyService
{
    private readonly IAppDbContext _dbContext;
    private readonly IStreamHasher _streamHasher;
    private readonly FrozenDictionary<StorageProviderType, IStorageProvider> _storageProviders;
    private readonly ILogger<FileReassemblyService> _logger;

    private const int BufferSize = 4096;

    public FileReassemblyService(
        IAppDbContext dbContext,
        IStreamHasher streamHasher,
        FrozenDictionary<StorageProviderType, IStorageProvider> storageProviders,
        ILogger<FileReassemblyService> logger)
    {
        _dbContext = dbContext;
        _streamHasher = streamHasher;
        _storageProviders = storageProviders;
        _logger = logger;
    }

    public async ValueTask ReassembleAsync(Guid fileId, string outputPath, CancellationToken cancellationToken)
    {
        var fileMetadata = await _dbContext.FileMetadata
            .Include(f => f.Chunks)
            .FirstOrDefaultAsync(f => f.Id == fileId, cancellationToken)
            .ConfigureAwait(false);

        if (fileMetadata is null)
            throw new InvalidOperationException($"File metadata with ID '{fileId}' not found.");

        _logger.ZLogInformation($"Starting reassembly for file '{fileMetadata.OriginalFileName}'.");

        var sortedChunks = fileMetadata.Chunks.OrderBy(c => c.ChunkIndex).ToList();

        try
        {
            const FileOptions options = FileOptions.Asynchronous | FileOptions.SequentialScan;

            await using var outputFileStream = new FileStream(outputPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, BufferSize, options);

            var downloadChannel = Channel.CreateBounded<(int Index, Stream Data, FileHash Hash)>(
                new BoundedChannelOptions(ConcurrencyConfiguration.IOBoundConcurrency) { FullMode = BoundedChannelFullMode.Wait });

            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            var producerTask = ProduceChunksAsync(sortedChunks, downloadChannel.Writer, linkedCts.Token);

            try
            {
                await ConsumeChunksAsync(sortedChunks, downloadChannel.Reader, outputFileStream, linkedCts.Token).ConfigureAwait(false);
                await producerTask.ConfigureAwait(false);
            }
            catch
            {
                await linkedCts.CancelAsync().ConfigureAwait(false);

                try { await producerTask.ConfigureAwait(false); } catch (OperationCanceledException) { }

                throw;
            }

            await outputFileStream.FlushAsync(cancellationToken).ConfigureAwait(false);
            outputFileStream.Position = 0;

            var finalHash = await _streamHasher.ComputeSha256Async(outputFileStream, cancellationToken).ConfigureAwait(false);

            if (finalHash == fileMetadata.Hash)
            {
                _logger.ZLogInformation($"Successfully reassembled file '{fileMetadata.OriginalFileName}'. Integrity verified.");
                return;
            }

            CleanupFailedReassembly(outputPath);
            throw new InvalidOperationException("Final checksum of reassembled file does not match the original. File is corrupt.");
        }
        catch
        {
            CleanupFailedReassembly(outputPath);
            throw;
        }
    }

    private async Task ProduceChunksAsync(
        List<ChunkMetadata> sortedChunks,
        ChannelWriter<(int Index, Stream Data, FileHash Hash)> writer,
        CancellationToken cancellationToken)
    {
        using var semaphore = new SemaphoreSlim(ConcurrencyConfiguration.IOBoundConcurrency);
        var downloadTasks = new Task<(int Index, Stream Data, FileHash Hash)>[sortedChunks.Count];

        try
        {
            for (var i = 0; i < sortedChunks.Count; i++)
            {
                downloadTasks[i] = DownloadSingleChunkAsync(sortedChunks[i], semaphore, cancellationToken);
            }

            for (var i = 0; i < downloadTasks.Length; i++)
            {
                var result = await downloadTasks[i].ConfigureAwait(false);
                await writer.WriteAsync(result, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"Error in chunk producer.");
            throw;
        }
        finally
        {
            writer.Complete();
        }
    }

    private async Task<(int Index, Stream Data, FileHash Hash)> DownloadSingleChunkAsync(
        ChunkMetadata chunk,
        SemaphoreSlim semaphore,
        CancellationToken ct)
    {
        await semaphore.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!_storageProviders.TryGetValue(chunk.StorageProviderType, out var provider))
                throw new InvalidOperationException($"Provider '{chunk.StorageProviderType}' not found.");

            var chunkStream = await provider.DownloadChunkAsync(chunk.StorageReference, ct).ConfigureAwait(false);

            var memoryStream = new MemoryStream();
            await chunkStream.CopyToAsync(memoryStream, ct).ConfigureAwait(false);
            await chunkStream.DisposeAsync().ConfigureAwait(false);
            memoryStream.Position = 0;

            return (chunk.ChunkIndex, memoryStream, chunk.Hash);
        }
        finally
        {
            semaphore.Release();
        }
    }

    private async Task ConsumeChunksAsync(
        List<ChunkMetadata> sortedChunks,
        ChannelReader<(int Index, Stream Data, FileHash Hash)> reader,
        FileStream outputFileStream,
        CancellationToken cancellationToken)
    {
        var expectedIndex = 0;

        await foreach (var (index, chunkStream, expectedHash) in reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            using (chunkStream)
            {
                if (index != expectedIndex)
                    throw new InvalidOperationException($"Chunk order violation: expected index {expectedIndex}, got {index}.");

                var downloadedChunkHash = await _streamHasher.ComputeSha256Async(chunkStream, cancellationToken).ConfigureAwait(false);
                if (downloadedChunkHash != expectedHash)
                    throw new InvalidOperationException($"Checksum mismatch for chunk {index}.");

                await chunkStream.CopyToAsync(outputFileStream, cancellationToken).ConfigureAwait(false);
                expectedIndex++;
            }
        }
    }

    private void CleanupFailedReassembly(string outputPath)
    {
        try
        {
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
                _logger.ZLogWarning($"Deleted partially reassembled file at '{outputPath}' due to an error.");
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"Failed to clean up partially reassembled file at '{outputPath}'.");
        }
    }
}