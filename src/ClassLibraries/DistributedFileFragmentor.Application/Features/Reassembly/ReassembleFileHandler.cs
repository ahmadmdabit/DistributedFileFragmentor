using System.Threading.Channels;

using DistributedFileFragmentor.Application.Abstractions.Data;
using DistributedFileFragmentor.Application.Abstractions.Hashing;
using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Domain.Entities;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Domain.ValueObjects;
using DistributedFileFragmentor.Shared.Common;

using Mediator;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Features.Reassembly;

/// <summary>
/// Handles reassembly of fragmented files from distributed storage.
/// Downloads chunks in parallel and writes sequentially to maintain file integrity.
/// Verifies chunk integrity and final file checksum during reassembly.
/// </summary>
public sealed class ReassembleFileHandler : ICommandHandler<ReassembleFileCommand>
{
    private readonly IAppDbContext _dbContext;
    private readonly IStreamHasher _streamHasher;
    private readonly IReadOnlyDictionary<StorageProviderType, IStorageProvider> _storageProviders;
    private readonly ILogger<ReassembleFileHandler> _logger;

    public const int BufferSize = 4096;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReassembleFileHandler"/> class.
    /// </summary>
    /// <param name="dbContext">The application database context.</param>
    /// <param name="streamHasher">The stream hasher for integrity verification.</param>
    /// <param name="storageProviders">The collection of available storage providers.</param>
    /// <param name="logger">The logger for recording reassembly events.</param>
    public ReassembleFileHandler(
        IAppDbContext dbContext,
        IStreamHasher streamHasher,
        IEnumerable<IStorageProvider> storageProviders,
        ILogger<ReassembleFileHandler> logger)
    {
        _dbContext = dbContext;
        _streamHasher = streamHasher;
        _storageProviders = storageProviders.ToDictionary(p => p.ProviderType);
        _logger = logger;
    }

    /// <summary>
    /// Handles the reassembly command.
    /// Uses producer-consumer pattern: parallel downloads, sequential writes.
    /// </summary>
    /// <param name="command">The reassembly command containing file ID and output path.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public async ValueTask<Unit> Handle(ReassembleFileCommand command, CancellationToken cancellationToken)
    {
        var fileMetadata = await _dbContext.FileMetadata
            .Include(f => f.Chunks)
            .FirstOrDefaultAsync(f => f.Id == command.FileId, cancellationToken)
            .ConfigureAwait(false);

        if (fileMetadata is null)
            throw new InvalidOperationException($"File metadata with ID '{command.FileId}' not found.");

        _logger.ZLogInformation($"Starting reassembly for file '{fileMetadata.OriginalFileName}'.");

        // Explicitly sort chunks by index to ensure correct file structure
        var sortedChunks = fileMetadata.Chunks.OrderBy(c => c.ChunkIndex).ToList();

        try
        {
            const FileOptions options = FileOptions.Asynchronous | FileOptions.SequentialScan;

            await using var outputFileStream = new FileStream(command.OutputPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, BufferSize, options);

            // Producer-consumer pattern: parallel downloads, sequential writes
            var downloadChannel = Channel.CreateBounded<(int Index, Stream Data, FileHash Hash)>(
                new BoundedChannelOptions(ConcurrencyConfiguration.IOBoundConcurrency) { FullMode = BoundedChannelFullMode.Wait });

            // Create a linked token source to cancel the producer if the consumer fails
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            // Producer: Download chunks in parallel but write sequentially
            var producerTask = ProduceChunksAsync(sortedChunks, downloadChannel.Writer, linkedCts.Token);

            try
            {
                // Consumer: Write chunks sequentially (required for file integrity)
                await ConsumeChunksAsync(sortedChunks, downloadChannel.Reader, outputFileStream, linkedCts.Token).ConfigureAwait(false);

                // Ensure producer completes successfully
                await producerTask.ConfigureAwait(false);
            }
            catch
            {
                // If consumer fails, cancel the producer to prevent deadlocks/hanging tasks
                await linkedCts.CancelAsync().ConfigureAwait(false);

                // Await the producer to ensure it cleans up (ignoring the cancellation exception)
                try { await producerTask.ConfigureAwait(false); } catch (OperationCanceledException) { }

                throw;
            }

            await outputFileStream.FlushAsync(cancellationToken).ConfigureAwait(false);
            outputFileStream.Position = 0;

            var finalHash = await _streamHasher.ComputeSha256Async(outputFileStream, cancellationToken).ConfigureAwait(false);

            if (finalHash == fileMetadata.Hash)
            {
                _logger.ZLogInformation($"Successfully reassembled file '{fileMetadata.OriginalFileName}'. Integrity verified.");
                return Unit.Value;
            }

            CleanupFailedReassembly(command.OutputPath);
            throw new InvalidOperationException("Final checksum of reassembled file does not match the original. File is corrupt.");
        }
        catch
        {
            CleanupFailedReassembly(command.OutputPath);
            throw;
        }
    }

    /// <summary>
    /// Producer: Downloads chunks in parallel (throttled) but writes to the channel in strict index order.
    /// This prevents race conditions where the consumer receives chunks out of order.
    /// </summary>
    private async Task ProduceChunksAsync(
        List<ChunkMetadata> sortedChunks,
        ChannelWriter<(int Index, Stream Data, FileHash Hash)> writer,
        CancellationToken cancellationToken)
    {
        // Semaphore to throttle the number of active downloads to prevent OOM
        using var semaphore = new SemaphoreSlim(ConcurrencyConfiguration.IOBoundConcurrency);
        var downloadTasks = new Task<(int Index, Stream Data, FileHash Hash)>[sortedChunks.Count];

        try
        {
            // 1. Start tasks: This creates the tasks but execution is throttled by the semaphore inside DownloadSingleChunkAsync
            for (var i = 0; i < sortedChunks.Count; i++)
            {
                downloadTasks[i] = DownloadSingleChunkAsync(sortedChunks[i], semaphore, cancellationToken);
            }

            // 2. Await in strict order: This ensures we write to the channel sequentially (0, 1, 2...)
            //    If chunk 5 finishes before chunk 0, we still wait for chunk 0 here.
            //    The semaphore ensures we don't have too many active streams open in memory.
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
        // Wait for a slot to become available
        await semaphore.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!_storageProviders.TryGetValue(chunk.StorageProviderType, out var provider))
                throw new InvalidOperationException($"Provider '{chunk.StorageProviderType}' not found.");

            var chunkStream = await provider.DownloadChunkAsync(chunk.StorageReference, ct).ConfigureAwait(false);
            
            // Buffer to MemoryStream to make it seekable (required for hashing)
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

    /// <summary>
    /// Consumer: Writes chunks sequentially to output file (required for file integrity).
    /// Verifies chunk hash before writing.
    /// </summary>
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
                // Verify chunk index order (critical for file integrity)
                // With the new Producer logic, this should never trigger unless the channel is corrupted.
                if (index != expectedIndex)
                    throw new InvalidOperationException($"Chunk order violation: expected index {expectedIndex}, got {index}.");

                // Verify chunk integrity before writing
                var downloadedChunkHash = await _streamHasher.ComputeSha256Async(chunkStream, cancellationToken).ConfigureAwait(false);
                if (downloadedChunkHash != expectedHash)
                    throw new InvalidOperationException($"Checksum mismatch for chunk {index}.");

                // Write chunk to output file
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