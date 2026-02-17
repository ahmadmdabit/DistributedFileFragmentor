namespace DistributedFileFragmentor.Application.Abstractions.Data;

/// <summary>
/// Provides database operations including raw SQL execution and transaction management.
/// Supports both parameterized and parameterless SQL commands with proper transaction handling.
/// </summary>
public interface IDatabaseOperations
{
    /// <summary>
    /// Executes a parameterized SQL command against the database.
    /// </summary>
    /// <param name="sql">SQL command text with parameter placeholders</param>
    /// <param name="parameters">Command parameters (prevents SQL injection)</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Number of rows affected</returns>
    ValueTask<int> ExecuteRawSqlAsync(string sql, object[] parameters, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a parameterless SQL command against the database.
    /// Only use for DDL or commands with no user-supplied values.
    /// </summary>
    ValueTask<int> ExecuteRawSqlAsync(string sql, CancellationToken cancellationToken = default);

    /// <summary>
    /// Begins a new database transaction.
    /// </summary>
    ValueTask BeginTransactionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits the current transaction.
    /// </summary>
    ValueTask CommitAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Rolls back the current transaction.
    /// </summary>
    ValueTask RollbackAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a transaction is currently active.
    /// </summary>
    bool HasActiveTransaction { get; }

    /// <summary>
    /// Executes the given action within a transaction scope.
    /// Automatically commits on success, rolls back on failure.
    /// This is the PREFERRED way to use transactions.
    /// </summary>
    ValueTask ExecuteInTransactionAsync(Func<CancellationToken, ValueTask> operation, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes the given function within a transaction scope, returning a result.
    /// Automatically commits on success, rolls back on failure.
    /// </summary>
    ValueTask<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken = default);
}