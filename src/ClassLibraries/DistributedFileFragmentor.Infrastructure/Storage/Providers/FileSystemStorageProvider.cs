using System.Runtime.CompilerServices;

using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Domain.ValueObjects;
using DistributedFileFragmentor.Infrastructure.Configuration;
using DistributedFileFragmentor.Shared.Common;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ZLogger;

namespace DistributedFileFragmentor.Infrastructure.Storage.Providers;

/// <summary>
/// Provides file system-based storage for fragmented file chunks.
/// Implements the <see cref="IStorageProvider"/> interface for distributed chunk storage.
/// </summary>
public class FileSystemStorageProvider : IStorageProvider
{
    private const string LowerThan1MB = "< 1 MB";
    private const string Between1And10MB = "1-10 MB";
    private const string Between10And50MB = "10-50 MB";
    private const string Between50And100MB = "50-100 MB";
    private const string GreaterThan100MB = "> 100 MB";
    private const string DefaultBasePathDirectoryName = "FileStorageChunks";

    private readonly string _basePath;
    private readonly ILogger<FileSystemStorageProvider> _logger;

    public const int BufferSize = 4096;

    public StorageProviderType ProviderType => StorageProviderType.FileSystem;

    public FileSystemStorageProvider(IOptions<FileSystemStorageOptions> options, ILogger<FileSystemStorageProvider> logger)
    {
        var configPath = options.Value.BasePath;

        // Defaulting logic
        var path = string.IsNullOrWhiteSpace(configPath)
            ? Path.Combine(AppContext.BaseDirectory, DefaultBasePathDirectoryName)
            : configPath;

        // Rooting logic
        var resolvedPath = Path.IsPathRooted(path)
            ? path
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, path));

        // Ensure _basePath always ends with separator for containment checks
        _basePath = resolvedPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        // Side effect: Ensure directory exists
        if (!Directory.Exists(_basePath))
        {
            Directory.CreateDirectory(_basePath);
        }

        _logger = logger;
    }

    /// <summary>
    /// Validates that a storage reference resolves within the configured base path.
    /// Prevents path traversal attacks via tampered database values.
    /// </summary>
    private string GetSafeFilePath(string storedReference)
    {
        var resolved = Path.GetFullPath(storedReference);
        if (!resolved.StartsWith(_basePath, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException(
                "Storage reference resolves outside the configured base path. Potential path traversal attempt.");
        return resolved;
    }

    /// <summary>
    /// <inheritdoc/>
    /// </summary>
    public async ValueTask<StorageReference> UploadChunkAsync(Guid chunkId, Stream data, CancellationToken cancellationToken = default)
    {
        // Use a string builder or pre-defined format if performance is ultra-critical,
        // but for file paths, this is generally acceptable.
        var filePath = Path.Combine(_basePath, chunkId.ToString("N") + ".dff");

        // Optimization: Use SequentialScan to hint the OS to prefetch data
        const FileOptions options = FileOptions.Asynchronous | FileOptions.SequentialScan;

        await using var fileStream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, options);

        // Reliability: Only seek if supported
        if (data.CanSeek && data.Position != 0)
        {
            data.Position = 0;
        }

        await data.CopyToAsync(fileStream, cancellationToken).ConfigureAwait(false);
        return new StorageReference(filePath);
    }

    /// <summary>
    /// <inheritdoc/>
    /// </summary>
    public ValueTask<Stream> DownloadChunkAsync(StorageReference storageReference, CancellationToken cancellationToken = default)
    {
        try
        {
            var safePath = GetSafeFilePath(storageReference.Value);

            const FileOptions options = FileOptions.Asynchronous | FileOptions.SequentialScan;

            var stream = new FileStream(
                safePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                4096,
                options);

            return ValueTask.FromResult<Stream>(stream);
        }
        catch (DirectoryNotFoundException ex)
        {
            throw new FileNotFoundException("Chunk storage directory not found.", storageReference.Value, ex);
        }
    }

    /// <summary>
    /// <inheritdoc/>
    /// </summary>
    public ValueTask DeleteChunkAsync(StorageReference storageReference, CancellationToken cancellationToken = default)
    {
        try
        {
            var safePath = GetSafeFilePath(storageReference.Value);
            if (File.Exists(safePath))
            {
                File.Delete(safePath);
            }
            return ValueTask.CompletedTask;
        }
        catch (Exception ex)
        {
            throw new IOException($"Failed to delete chunk at '{storageReference.Value}'.", ex);
        }
    }

    /// <summary>
    /// <inheritdoc/>
    /// </summary>
    public async ValueTask<StorageStateInfo> GetStateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!Directory.Exists(_basePath))
            {
                return new StorageStateInfo(
                    ProviderType,
                    TotalChunksStored: 0,
                    TotalBytesUsed: 0,
                    UniqueFilesReferenced: 0,
                    LastModified: DateTime.UtcNow,
                    HealthStatus: StorageHealthStatus.Healthy);
            }

            // Use a channel-like approach with Interlocked for lock-free aggregation
            var totalChunks = 0L;
            var totalBytes = 0L;
            var lastModifiedTicks = DateTime.MinValue.Ticks;

            // Tune MaxDegreeOfParallelism to avoid overwhelming the filesystem.
            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = ConcurrencyConfiguration.IOBoundConcurrency,
                CancellationToken = cancellationToken
            };

            // Directory.EnumerateFiles returns IEnumerable<string> — wrap as IAsyncEnumerable
            // Parallel.ForEachAsync accepts IEnumerable<T> directly (.NET 6+)
            await Parallel.ForEachAsync(
                Directory.EnumerateFiles(_basePath, "*.dff", SearchOption.TopDirectoryOnly),
                parallelOptions,
                (filePath, ct) =>
                {
                    try
                    {
                        var fileInfo = new FileInfo(filePath);

                        // Lock-free aggregation via Interlocked
                        Interlocked.Increment(ref totalChunks);
                        Interlocked.Add(ref totalBytes, fileInfo.Length);

                        // Atomically update lastModifiedTicks to track the maximum
                        var fileModifiedTicks = fileInfo.LastWriteTimeUtc.Ticks;
                        SpinWaitUpdateMax(ref lastModifiedTicks, fileModifiedTicks);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // Log but continue enumeration — single file failure is non-fatal
                        _logger.ZLogError(ex, $"Error reading file info for {filePath}");
                    }

                    return ValueTask.CompletedTask;
                }).ConfigureAwait(false);

            var lastModified = lastModifiedTicks == DateTime.MinValue.Ticks
                ? DateTime.UtcNow
                : new DateTime(lastModifiedTicks, DateTimeKind.Utc);

            return new StorageStateInfo(
                ProviderType,
                TotalChunksStored: totalChunks,
                TotalBytesUsed: totalBytes,
                UniqueFilesReferenced: 0, // Will be computed by handler from database
                LastModified: lastModified,
                HealthStatus: StorageHealthStatus.Healthy);
        }
        catch (OperationCanceledException)
        {
            throw; // Respect cancellation — do not swallow
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"Error retrieving storage state");
            return new StorageStateInfo(
                ProviderType,
                TotalChunksStored: 0,
                TotalBytesUsed: 0,
                UniqueFilesReferenced: 0,
                LastModified: DateTime.UtcNow,
                HealthStatus: StorageHealthStatus.Degraded);
        }
    }

    /// <summary>
    /// <inheritdoc/>
    /// </summary>
    public async ValueTask<StorageDebugInfo> GetDebugInfoAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!Directory.Exists(_basePath))
            {
                return CreateEmptyDebugInfo();
            }

            // Lock-free atomic counters for parallel aggregation
            var totalChunks = 0L;
            var totalBytes = 0L;
            var largestChunk = 0L;
            var smallestChunk = long.MaxValue;

            // Distribution bucket counters — lock-free via Interlocked
            var countBelow1MB = 0L;
            var count1To10MB = 0L;
            var count10To50MB = 0L;
            var count50To100MB = 0L;
            var countAbove100MB = 0L;

            // Thread-safe collection for individual sizes (needed for average calculation)
            // ConcurrentBag<T> is optimized for concurrent Add + enumeration
            //var chunkSizes = new ConcurrentBag<long>();

            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = ConcurrencyConfiguration.IOBoundConcurrency,
                CancellationToken = cancellationToken
            };

            // Lazy enumeration — no .ToList(), no upfront materialization
            await Parallel.ForEachAsync(
                Directory.EnumerateFiles(_basePath, "*.dff", SearchOption.TopDirectoryOnly),
                parallelOptions,
                (filePath, ct) =>
                {
                    try
                    {
                        var fileInfo = new FileInfo(filePath);
                        var length = fileInfo.Length;

                        // Aggregate counters — lock-free
                        Interlocked.Increment(ref totalChunks);
                        Interlocked.Add(ref totalBytes, length);

                        // Track min/max — lock-free CAS loops
                        SpinWaitUpdateMax(ref largestChunk, length);
                        SpinWaitUpdateMin(ref smallestChunk, length);

                        // Classify into distribution bucket — single pass, no post-processing
                        ClassifyIntoBucket(
                            length,
                            ref countBelow1MB,
                            ref count1To10MB,
                            ref count10To50MB,
                            ref count50To100MB,
                            ref countAbove100MB);

                        // Store individual size for potential future use
                        // (average is computed from totalBytes / totalChunks — no enumeration needed)
                        // Only add if genuinely needed downstream; otherwise REMOVE this line
                        // chunkSizes.Add(length);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.ZLogError(ex, $"Error reading file info for {filePath}");
                    }

                    return ValueTask.CompletedTask;
                }).ConfigureAwait(false);

            if (totalChunks == 0)
            {
                return CreateEmptyDebugInfo();
            }

            // All aggregation already done in parallel — no post-processing passes
            var distribution = new Dictionary<string, int>
            {
                { LowerThan1MB, (int)Interlocked.Read(ref countBelow1MB) },
                { Between1And10MB, (int)Interlocked.Read(ref count1To10MB) },
                { Between10And50MB, (int)Interlocked.Read(ref count10To50MB) },
                { Between50And100MB, (int)Interlocked.Read(ref count50To100MB) },
                { GreaterThan100MB, (int)Interlocked.Read(ref countAbove100MB) }
            };

            return new StorageDebugInfo(
                ProviderType,
                TotalChunks: totalChunks,
                TotalBytes: totalBytes,
                AverageChunkSize: totalBytes / totalChunks,
                LargestChunk: largestChunk,
                SmallestChunk: Interlocked.Read(ref smallestChunk),
                ChunkSizeDistribution: distribution,
                QueryExecutedAt: DateTime.UtcNow);
        }
        catch (OperationCanceledException)
        {
            throw; // Respect cancellation — never swallow
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"Error retrieving debug info");
            return CreateEmptyDebugInfo();
        }
    }

    /// <summary>
    /// Classifies a file size into the appropriate distribution bucket using lock-free atomics.
    /// Single evaluation per file — eliminates the 5× LINQ passes in the original code.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ClassifyIntoBucket(
        long length,
        ref long countBelow1MB,
        ref long count1To10MB,
        ref long count10To50MB,
        ref long count50To100MB,
        ref long countAbove100MB)
    {
        const long _1MB = 1024L * 1024;
        const long _10MB = 10L * 1024 * 1024;
        const long _50MB = 50L * 1024 * 1024;
        const long _100MB = 100L * 1024 * 1024;

        // Ordered by expected frequency (small chunks most common in chunked storage)
        if (length < _1MB)
        {
            Interlocked.Increment(ref countBelow1MB);
        }
        else if (length < _10MB)
        {
            Interlocked.Increment(ref count1To10MB);
        }
        else if (length < _50MB)
        {
            Interlocked.Increment(ref count10To50MB);
        }
        else if (length < _100MB)
        {
            Interlocked.Increment(ref count50To100MB);
        }
        else
        {
            Interlocked.Increment(ref countAbove100MB);
        }
    }

    /// <summary>
    /// Lock-free compare-and-swap(CAS) loop to atomically track the maximum value.
    /// Avoids locks entirely — ideal for high-contention parallel aggregation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SpinWaitUpdateMax(ref long location, long candidate)
    {
        long current;
        do
        {
            current = Interlocked.Read(ref location);
            if (candidate <= current)
            {
                return; // Current is already >= candidate, nothing to do
            }
        }
        while (Interlocked.CompareExchange(ref location, candidate, current) != current);
    }

    /// <summary>
    /// Lock-free compare-and-swap(CAS) loop to atomically track the minimum value.
    /// Avoids locks entirely — ideal for high-contention parallel aggregation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SpinWaitUpdateMin(ref long location, long candidate)
    {
        long current;
        do
        {
            current = Interlocked.Read(ref location);
            if (candidate >= current)
                return;
        }
        while (Interlocked.CompareExchange(ref location, candidate, current) != current);
    }

    /// <summary>
    /// Creates a consistent empty debug info response.
    /// Eliminates the duplicated empty-result construction scattered throughout the method.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private StorageDebugInfo CreateEmptyDebugInfo()
    {
        return new StorageDebugInfo(
            ProviderType,
            TotalChunks: 0,
            TotalBytes: 0,
            AverageChunkSize: 0,
            LargestChunk: 0,
            SmallestChunk: 0,
            ChunkSizeDistribution: new Dictionary<string, int>(),
            QueryExecutedAt: DateTime.UtcNow);
    }
}