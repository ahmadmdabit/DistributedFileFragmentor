using DistributedFileFragmentor.Application.Abstractions.Services;
using DistributedFileFragmentor.Shared.Common;

using Mediator;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Features.FileOperations.Fragmentation;

/// <summary>
/// Handles fragmentation of one or more files.
/// Orchestrates parallel processing with isolated scopes.
/// </summary>
public sealed class FragmentFilesHandler : ICommandHandler<FragmentFilesCommand, FragmentFilesResult>
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<FragmentFilesHandler> _logger;

    public FragmentFilesHandler(IServiceScopeFactory scopeFactory, ILogger<FragmentFilesHandler> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async ValueTask<FragmentFilesResult> Handle(FragmentFilesCommand command, CancellationToken cancellationToken)
    {
        var concurrency = command.FilePaths.Count == 1 ? 1 : ConcurrencyConfiguration.BatchConcurrency;

        var (successful, failed) = await BatchOrchestrator.ExecuteAsync<string, FragmentSuccess, FragmentFailure>(
            inputs: command.FilePaths,
            scopeFactory: _scopeFactory,
            execute: static async (sp, filePath, ct) =>
            {
                var fileId = await sp.GetRequiredService<IFileFragmentationService>()
                    .FragmentAsync(filePath, ct).ConfigureAwait(false);
                return new FragmentSuccess(filePath, fileId);
            },
            onFailure: static (filePath, ex) => new FragmentFailure(filePath, ex.Message),
            concurrency: concurrency,
            progress: command.Progress,
            cancellationToken: cancellationToken);

        _logger.ZLogInformation($"Fragmentation completed. Successful: {successful.Count}, Failed: {failed.Count}");
        if (!successful.IsEmpty)
        {
            foreach (var (path, fileId) in successful)
                _logger.ZLogInformation($"  {path} -> {fileId}");
        }
        if (!failed.IsEmpty)
        {
            foreach (var (path, error) in failed)
                _logger.ZLogWarning($"  FAILED {path}: {error}");
        }

        return new FragmentFilesResult(
            successful.ToDictionary(x => x.FilePath, x => x.FileId),
            failed.ToDictionary(x => x.FilePath, x => x.Error));
    }
}

public readonly record struct FragmentSuccess(string FilePath, Guid FileId);
public readonly record struct FragmentFailure(string FilePath, string Error);