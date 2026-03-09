using DistributedFileFragmentor.Application.Abstractions.Services;
using DistributedFileFragmentor.Shared.Common;

using Mediator;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Features.FileOperations.Delete;

/// <summary>
/// Handles deletion of one or more files and their chunks.
/// Orchestrates parallel processing with isolated scopes.
/// </summary>
public sealed class DeleteFilesHandler : ICommandHandler<DeleteFilesCommand, DeleteFilesResult>
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DeleteFilesHandler> _logger;

    public DeleteFilesHandler(IServiceScopeFactory scopeFactory, ILogger<DeleteFilesHandler> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async ValueTask<DeleteFilesResult> Handle(DeleteFilesCommand command, CancellationToken cancellationToken)
    {
        var concurrency = command.FileIds.Count == 1 ? 1 : ConcurrencyConfiguration.BatchConcurrency;

        var (successful, failed) = await BatchOrchestrator.ExecuteAsync(
            inputs: command.FileIds,
            scopeFactory: _scopeFactory,
            execute: static async (sp, fileId, ct) =>
            {
                var result = await sp.GetRequiredService<IFileDeletionService>()
                    .DeleteAsync(fileId, ct).ConfigureAwait(false);
                if (!result.Success)
                    throw new InvalidOperationException(result.ErrorMessage ?? "Unknown error");
                return result;
            },
            onFailure: static (fileId, ex) => new DeleteFileResult(false, fileId, 0, ex.Message),
            concurrency: concurrency,
            progress: command.Progress,
            cancellationToken: cancellationToken);

        var totalChunks = successful.Sum(r => r.ChunksDeleted);
        var failedDict = failed.ToDictionary(r => r.FileId, r => r.ErrorMessage ?? "Unknown error");

        _logger.ZLogInformation($"Deletion completed. Successful: {successful.Count}, Failed: {failed.Count}, Chunks: {totalChunks}");
        if (!failed.IsEmpty)
        {
            foreach (var (success, id, chunksDeleted, error) in failed)
                _logger.ZLogWarning($"  FAILED {id}: {error}");
        }

        return new DeleteFilesResult(command.FileIds.Count, successful.Count, failed.Count, totalChunks, failedDict);
    }
}