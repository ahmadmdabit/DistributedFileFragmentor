using DistributedFileFragmentor.Application.Abstractions.Services;
using DistributedFileFragmentor.Shared.Common;

using Mediator;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Application.Features.FileOperations.Reassembly;

/// <summary>
/// Handles reassembly of one or more fragmented files.
/// Orchestrates parallel processing with isolated scopes.
/// </summary>
public sealed class ReassembleFilesHandler : ICommandHandler<ReassembleFilesCommand, ReassembleFilesResult>
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ReassembleFilesHandler> _logger;

    public ReassembleFilesHandler(IServiceScopeFactory scopeFactory, ILogger<ReassembleFilesHandler> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async ValueTask<ReassembleFilesResult> Handle(ReassembleFilesCommand command, CancellationToken cancellationToken)
    {
        var concurrency = command.ReassemblyRequests.Count == 1 ? 1 : ConcurrencyConfiguration.BatchConcurrency;

        var (successful, failed) = await BatchOrchestrator.ExecuteAsync<ReassemblyRequest, Guid, ReassembleFailure>(
            inputs: command.ReassemblyRequests,
            scopeFactory: _scopeFactory,
            execute: static async (sp, request, ct) =>
            {
                await sp.GetRequiredService<IFileReassemblyService>()
                    .ReassembleAsync(request.FileId, request.OutputPath, ct).ConfigureAwait(false);
                return request.FileId;
            },
            onFailure: static (request, ex) => new ReassembleFailure(request.FileId, ex.Message),
            concurrency: concurrency,
            progress: command.Progress,
            cancellationToken: cancellationToken);

        _logger.ZLogInformation($"Reassembly completed. Successful: {successful.Count}, Failed: {failed.Count}");
        if (!failed.IsEmpty)
        {
            foreach (var (id, error) in failed)
                _logger.ZLogWarning($"  FAILED {id}: {error}");
        }

        return new ReassembleFilesResult(
            command.ReassemblyRequests.Count,
            successful.Count,
            failed.Count,
            failed.ToDictionary(x => x.FileId, x => x.Error));
    }
}

public readonly record struct ReassemblyRequest(Guid FileId, string OutputPath);
public readonly record struct ReassembleFailure(Guid FileId, string Error);