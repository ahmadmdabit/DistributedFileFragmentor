using System.Reflection;

using DistributedFileFragmentor.Application.Abstractions.Data;
using DistributedFileFragmentor.Domain.Entities;
using DistributedFileFragmentor.Infrastructure.Storage.Providers;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DistributedFileFragmentor.Infrastructure.Data;

public class AppDbContext : DbContext, IAppDbContext
{
    private readonly DatabaseOperationsImpl _databaseOperations;

    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
        _databaseOperations = new DatabaseOperationsImpl(this);
    }

    /// <inheritdoc/>
    public DbSet<ChunkMetadata> ChunkMetadata => Set<ChunkMetadata>();

    /// <inheritdoc/>
    public DbSet<FileMetadata> FileMetadata => Set<FileMetadata>();

    /// <inheritdoc/>
    public DbSet<UploadSession> UploadSessions => Set<UploadSession>();

    /// <inheritdoc/>
    public IDatabaseOperations DatabaseOperations => _databaseOperations;

    /// <summary>
    /// <para>Internal DbSet for database-backed chunk storage.</para>
    /// <para>
    /// ARCHITECTURAL RATIONALE (Clean Architecture - Encapsulation):
    /// ChunkBlob is intentionally internal (not exposed via IAppDbContext) to maintain
    /// strict layer separation and prevent leaky abstractions:
    /// </para>
    /// <para>
    /// 1. STORAGE IMPLEMENTATION DETAIL
    ///    - ChunkBlob represents the physical storage format (byte[] in SQL Server)
    ///    - Application layer works with ChunkMetadata (domain entity)
    ///    - Infrastructure layer owns the storage format
    /// </para>
    /// <para>
    /// 2. PREVENTS LAYER VIOLATION
    ///    - If ChunkBlob were public, Application layer could bypass IStorageProvider
    ///    - Would violate Strategy pattern (Application should use abstraction, not implementation)
    ///    - Couples Application to Infrastructure storage details
    /// </para>
    /// <para>
    /// 3. ENABLES FUTURE FLEXIBILITY
    ///    - Can change database schema (e.g., FILESTREAM, varbinary(max), external blob storage)
    ///    - Application layer remains unchanged
    ///    - Storage provider implementation is isolated
    /// </para>
    /// <para>
    /// 4. MAINTENANCE OPERATIONS (Cleanup)
    ///    - Cleanup logic resides in Infrastructure layer (ICleanupService)
    ///    - Application layer (CleanupOrphanedChunksHandler) delegates via interface
    ///    - Maintains encapsulation while enabling multi-presentation layer reuse
    /// </para>
    ///
    /// USAGE:
    /// - DatabaseStorageProvider: Direct access (same assembly)
    /// - ICleanupService implementation: Direct access (same assembly)
    /// - Application layer: Via ICleanupService interface (abstraction)
    /// - Tests: Via context.Set<ChunkBlob>() (internal assembly access)
    /// </summary>
    internal DbSet<ChunkBlob> ChunkBlobs => Set<ChunkBlob>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
        base.OnModelCreating(modelBuilder);
    }

    /// <summary>
    /// <para>
    /// Internal implementation of <see cref="IDatabaseOperations"/>.
    /// Encapsulates raw database operations while maintaining abstraction boundary.
    /// </para>
    /// <para>
    /// Lifetime: Scoped to the DbContext it wraps. Does NOT own the DbContext —
    /// the caller (or DI container) is responsible for DbContext disposal.
    /// </para>
    /// <para>
    /// Thread safety: NOT thread-safe. Must be used from a single async flow,
    /// matching DbContext's own thread-safety contract.
    /// </para>
    /// </summary>
    private sealed class DatabaseOperationsImpl : IDatabaseOperations, IAsyncDisposable
    {
        private readonly AppDbContext _context;
        private bool _disposed;

        public DatabaseOperationsImpl(AppDbContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            _context = context;
        }

        /// <inheritdoc/>
        public bool HasActiveTransaction =>
            !_disposed && _context.Database.CurrentTransaction is not null;

        /// <inheritdoc/>
        public async ValueTask<int> ExecuteRawSqlAsync(string sql, object[] parameters, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentException.ThrowIfNullOrWhiteSpace(sql);

            return await _context.Database
                .ExecuteSqlRawAsync(sql, parameters, cancellationToken)
                .ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async ValueTask<int> ExecuteRawSqlAsync(string sql, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentException.ThrowIfNullOrWhiteSpace(sql);

            return await _context.Database
                .ExecuteSqlRawAsync(sql, cancellationToken)
                .ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async ValueTask BeginTransactionAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_context.Database.CurrentTransaction is not null)
            {
                throw new InvalidOperationException(
                    "A transaction is already active. Nested transactions are not supported. " +
                    "Commit or rollback the current transaction before beginning a new one.");
            }

            await _context.Database
                .BeginTransactionAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async ValueTask CommitAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            var transaction = _context.Database.CurrentTransaction
                ?? throw new InvalidOperationException("No active transaction to commit.");

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async ValueTask RollbackAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            var transaction = _context.Database.CurrentTransaction
                ?? throw new InvalidOperationException("No active transaction to roll back.");

            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async ValueTask ExecuteInTransactionAsync(Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentNullException.ThrowIfNull(operation);

            // Use EF Core's built-in execution strategy awareness
            var strategy = _context.Database.CreateExecutionStrategy();

            await strategy.ExecuteAsync(async ct =>
            {
                await using var transaction = await _context.Database
                    .BeginTransactionAsync(ct)
                    .ConfigureAwait(false);

                try
                {
                    await operation(ct).ConfigureAwait(false);
                    await transaction.CommitAsync(ct).ConfigureAwait(false);
                }
                catch
                {
                    // Transaction.DisposeAsync() will rollback if not committed.
                    // Explicit rollback is still called for clarity and to ensure
                    // immediate lock release rather than waiting for disposal.
                    await RollbackSafeAsync(transaction, ct).ConfigureAwait(false);
                    throw;
                }
            }, cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async ValueTask<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentNullException.ThrowIfNull(operation);

            var strategy = _context.Database.CreateExecutionStrategy();

            return await strategy.ExecuteAsync(async ct =>
            {
                await using var transaction = await _context.Database
                    .BeginTransactionAsync(ct)
                    .ConfigureAwait(false);

                try
                {
                    var result = await operation(ct).ConfigureAwait(false);
                    await transaction.CommitAsync(ct).ConfigureAwait(false);
                    return result;
                }
                catch
                {
                    await RollbackSafeAsync(transaction, ct).ConfigureAwait(false);
                    throw;
                }
            }, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Attempts rollback without throwing. If rollback itself fails
        /// (e.g., broken connection), the original exception is preserved.
        /// </summary>
        private static async ValueTask RollbackSafeAsync(IDbContextTransaction transaction, CancellationToken cancellationToken)
        {
            try
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // Swallow rollback failure — the original exception is more important.
                // Transaction.DisposeAsync() will attempt cleanup regardless.
            }
        }

        /// <summary>
        /// Disposes any active transaction. Does NOT dispose the DbContext
        /// (ownership belongs to the caller / DI container).
        /// </summary>
        public async ValueTask DisposeAsync()
        {
            if (_disposed)
                return;

            _disposed = true;

            // If there's an uncommitted transaction, dispose it (triggers rollback)
            if (_context.Database.CurrentTransaction is { } transaction)
            {
                await transaction.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}