using System.Data;
using System.Runtime.CompilerServices;

using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Domain.ValueObjects;
using DistributedFileFragmentor.Infrastructure.Data;
using DistributedFileFragmentor.Shared.Common.IO;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Infrastructure.Storage.Providers;

public class DatabaseStorageProvider : IStorageProvider
{
    private const string LowerThan1MB = "< 1 MB";
    private const string Between1And10MB = "1-10 MB";
    private const string Between10And50MB = "10-50 MB";
    private const string Between50And100MB = "50-100 MB";
    private const string GreaterThan100MB = "> 100 MB";

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ILogger<DatabaseStorageProvider> _logger;

    public StorageProviderType ProviderType => StorageProviderType.Database;

    public DatabaseStorageProvider(IDbContextFactory<AppDbContext> dbContextFactory, ILogger<DatabaseStorageProvider> logger)
    {
        _dbContextFactory = dbContextFactory;
        _logger = logger;
    }

    /// <summary>
    /// <inheritdoc/>
    /// </summary>
    public async ValueTask<StorageReference> UploadChunkAsync(Guid chunkId, Stream data, CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var content = await data.ReadStreamToArrayAsync(cancellationToken).ConfigureAwait(false);

        dbContext.ChunkBlobs.Add(new ChunkBlob { Id = chunkId, Content = content });
        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new StorageReference(chunkId.ToString());
    }

    /// <summary>
    /// <inheritdoc/>
    /// </summary>
    public async ValueTask<Stream> DownloadChunkAsync(StorageReference storageReference, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(storageReference.Value, out var chunkId))
        {
            throw new ArgumentException("Invalid storage reference for Database provider.", nameof(storageReference));
        }

        // Get connection string without keeping a DbContext alive
        string? connectionString;
        await using (var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false))
        {
            connectionString = dbContext.Database.GetConnectionString();
        }

        if (string.IsNullOrEmpty(connectionString))
            throw new InvalidOperationException("Database connection string is null.");

        var connection = new SqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            var command = new SqlCommand("SELECT Content FROM ChunkBlobs WHERE Id = @Id", connection);
            command.Parameters.AddWithValue("@Id", chunkId);

            // CommandBehavior.SequentialAccess is CRITICAL for streaming large BLOBs
            // CommandBehavior.CloseConnection ensures connection is closed when reader is closed
            var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess | CommandBehavior.CloseConnection, cancellationToken)
                .ConfigureAwait(false);

            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                // Get the stream from the reader.
                // We wrap it to ensure the reader (and thus connection) is disposed when the stream is disposed.
                var sqlStream = reader.GetStream(0);
                return new SqlChunkStream(sqlStream, reader, connection);
            }
            else
            {
                await reader.DisposeAsync().ConfigureAwait(false);
                await connection.DisposeAsync().ConfigureAwait(false);
                throw new FileNotFoundException($"Chunk with ID '{storageReference}' not found in the database.");
            }
        }
        catch
        {
            // Ensure cleanup on failure
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Wrapper to ensure SqlDataReader and SqlConnection are disposed when the stream is closed.
    /// </summary>
    private sealed class SqlChunkStream : Stream
    {
        private readonly Stream _innerStream;
        private readonly SqlDataReader _reader;
        private readonly SqlConnection _connection;

        public SqlChunkStream(Stream innerStream, SqlDataReader reader, SqlConnection connection)
        {
            _innerStream = innerStream;
            _reader = reader;
            _connection = connection;
        }

        public override bool CanRead => _innerStream.CanRead;
        public override bool CanSeek => _innerStream.CanSeek;
        public override bool CanWrite => _innerStream.CanWrite;
        public override long Length => _innerStream.Length;
        public override long Position { get => _innerStream.Position; set => _innerStream.Position = value; }

        public override void Flush() => _innerStream.Flush();

        public override int Read(byte[] buffer, int offset, int count) => _innerStream.Read(buffer, offset, count);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => _innerStream.ReadAsync(buffer, offset, count, cancellationToken);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => _innerStream.ReadAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => _innerStream.Seek(offset, origin);

        public override void SetLength(long value) => _innerStream.SetLength(value);

        public override void Write(byte[] buffer, int offset, int count) => _innerStream.Write(buffer, offset, count);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _innerStream.Dispose(); } catch { }
                try { _reader.Dispose(); } catch { }
                try { _connection.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            try { await _innerStream.DisposeAsync().ConfigureAwait(false); } catch { }
            try { await _reader.DisposeAsync().ConfigureAwait(false); } catch { }
            try { await _connection.DisposeAsync().ConfigureAwait(false); } catch { }
            await base.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// <inheritdoc/>
    /// <para>
    /// • Single round trip (DELETE WHERE)<br/>
    /// • Zero entity materialization<br/>
    /// • Zero blob content loaded<br/>
    /// • Zero change tracking overhead<br/>
    /// • Idempotent (no exception on not-found)<br/>
    /// • EF Core handles parameterization + SQL injection prevention<br/>
    /// </para>
    /// </summary>
    public async ValueTask DeleteChunkAsync(StorageReference storageReference, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(storageReference.Value, out var chunkId))
        {
            throw new ArgumentException("Invalid storage reference for Database provider.", nameof(storageReference));
        }

        await using var dbContext = await _dbContextFactory
            .CreateDbContextAsync(cancellationToken)
            .ConfigureAwait(false);

        await dbContext.ChunkBlobs
            .Where(c => c.Id == chunkId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// <inheritdoc/>
    /// </summary>
    public async ValueTask<StorageStateInfo> GetStateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var dbContext = await _dbContextFactory
                .CreateDbContextAsync(cancellationToken)
                .ConfigureAwait(false);

            // Single round trip: COUNT + SUM in one query
            // SQL generated:
            //   SELECT
            //     COUNT(*) AS TotalChunks,
            //     COALESCE(SUM(CAST(DATALENGTH([Content]) AS BIGINT)), 0) AS TotalBytes
            //   FROM [ChunkBlobs]
            var stats = await dbContext.ChunkBlobs
                .AsNoTracking()
                .GroupBy(_ => 1) // Forces single-row aggregate result
                .Select(g => new
                {
                    TotalChunks = g.Count(),
                    TotalBytes = g.Sum(b => (long)b.Content.Length)
                })
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            return new StorageStateInfo(
                ProviderType,
                TotalChunksStored: stats?.TotalChunks ?? 0,
                TotalBytesUsed: stats?.TotalBytes ?? 0L,
                UniqueFilesReferenced: 0,
                LastModified: DateTime.UtcNow,
                HealthStatus: StorageHealthStatus.Healthy);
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
            await using var dbContext = await _dbContextFactory
                .CreateDbContextAsync(cancellationToken)
                .ConfigureAwait(false);

            // ENTIRE computation happens server-side in a SINGLE query
            // SQL Server is orders of magnitude faster at aggregation than C# over transferred data
            //
            // Generated SQL:
            //   SELECT
            //     COUNT(*)                                                    AS TotalChunks,
            //     COALESCE(SUM(CAST(DATALENGTH(Content) AS BIGINT)), 0)      AS TotalBytes,
            //     COALESCE(MAX(DATALENGTH(Content)), 0)                      AS LargestChunk,
            //     COALESCE(MIN(DATALENGTH(Content)), 0)                      AS SmallestChunk,
            //     SUM(CASE WHEN DATALENGTH(Content) < 1048576 THEN 1 ELSE 0 END)              AS Below1MB,
            //     SUM(CASE WHEN DATALENGTH(Content) >= 1048576
            //              AND  DATALENGTH(Content) < 10485760 THEN 1 ELSE 0 END)             AS Between1And10MB,
            //     SUM(CASE WHEN DATALENGTH(Content) >= 10485760
            //              AND  DATALENGTH(Content) < 52428800 THEN 1 ELSE 0 END)             AS Between10And50MB,
            //     SUM(CASE WHEN DATALENGTH(Content) >= 52428800
            //              AND  DATALENGTH(Content) < 104857600 THEN 1 ELSE 0 END)            AS Between50And100MB,
            //     SUM(CASE WHEN DATALENGTH(Content) >= 104857600 THEN 1 ELSE 0 END)           AS Above100MB
            //   FROM ChunkBlobs

            const int _1MB = 1024 * 1024;
            const int _10MB = 10 * 1024 * 1024;
            const int _50MB = 50 * 1024 * 1024;
            const int _100MB = 100 * 1024 * 1024;

            var stats = await dbContext.ChunkBlobs
                .AsNoTracking()
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    TotalChunks = g.Count(),
                    TotalBytes = g.Sum(b => (long)b.Content.Length),
                    LargestChunk = (long?)g.Max(b => (long)b.Content.Length) ?? 0L,
                    SmallestChunk = (long?)g.Min(b => (long)b.Content.Length) ?? 0L,
                    Below1MB = g.Sum(b => b.Content.Length < _1MB ? 1 : 0),
                    Between1And10MB = g.Sum(b => b.Content.Length >= _1MB
                                              && b.Content.Length < _10MB ? 1 : 0),
                    Between10And50MB = g.Sum(b => b.Content.Length >= _10MB
                                               && b.Content.Length < _50MB ? 1 : 0),
                    Between50And100MB = g.Sum(b => b.Content.Length >= _50MB
                                                && b.Content.Length < _100MB ? 1 : 0),
                    Above100MB = g.Sum(b => b.Content.Length >= _100MB ? 1 : 0)
                })
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            if (stats is null || stats.TotalChunks == 0)
            {
                return CreateEmptyDebugInfo();
            }

            var distribution = new Dictionary<string, int>(5)
            {
                { LowerThan1MB, stats.Below1MB },
                { Between1And10MB, stats.Between1And10MB },
                { Between10And50MB, stats.Between10And50MB },
                { Between50And100MB, stats.Between50And100MB },
                { GreaterThan100MB, stats.Above100MB }
            };

            return new StorageDebugInfo(
                ProviderType,
                TotalChunks: stats.TotalChunks,
                TotalBytes: stats.TotalBytes,
                AverageChunkSize: stats.TotalBytes / stats.TotalChunks,
                LargestChunk: stats.LargestChunk,
                SmallestChunk: stats.SmallestChunk,
                ChunkSizeDistribution: distribution,
                QueryExecutedAt: DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"Error retrieving debug info");
            return CreateEmptyDebugInfo();
        }
    }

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