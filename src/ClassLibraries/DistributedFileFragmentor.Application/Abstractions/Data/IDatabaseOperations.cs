namespace DistributedFileFragmentor.Application.Abstractions.Data;

public interface IDatabaseOperations
{
    ValueTask<int> ExecuteRawSqlAsync(string sql, CancellationToken cancellationToken = default);

    ValueTask BeginTransactionAsync(CancellationToken cancellationToken = default);

    ValueTask CommitAsync(CancellationToken cancellationToken = default);
}