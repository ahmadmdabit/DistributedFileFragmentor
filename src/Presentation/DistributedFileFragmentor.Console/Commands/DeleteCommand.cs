using System.CommandLine;

using DistributedFileFragmentor.Application.Abstractions.Data;
using DistributedFileFragmentor.Application.Features.FileOperations.Delete;
using DistributedFileFragmentor.Console.Services;

using Mediator;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Console.Commands;

internal static class DeleteCommand
{
    public static Command GetCommand(IServiceProvider services)
    {
        var command = new Command("delete", "Deletes one or more files and their chunks from storage.");

        var idsOption = new Option<Guid[]?>("--ids", "-i")
        {
            Description = "One or more file IDs to delete.",
            AllowMultipleArgumentsPerToken = true
        };
        var allOption = new Option<bool>("--all") { Description = "Delete all files from storage." };
        command.Add(idsOption);
        command.Add(allOption);

        command.SetAction(async (parseResult, ct) =>
        {
            var ids = parseResult.GetValue(idsOption);
            var deleteAll = parseResult.GetValue(allOption);

            var mediator = services.GetRequiredService<IMediator>();
            var logger = services.GetRequiredService<ILogger<Program>>();

            IReadOnlyList<Guid> fileIds;
            if (deleteAll)
            {
                await using var scope = services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
                fileIds = await db.FileMetadata.Select(f => f.Id).ToListAsync(ct);
                if (fileIds.Count == 0) { logger.ZLogInformation($"No files found."); return; }
                logger.ZLogWarning($"About to delete {fileIds.Count} file(s). Confirm? (y/N)");
                if (System.Console.ReadLine()?.Trim().ToLowerInvariant() != "y") { logger.ZLogInformation($"Cancelled."); return; }
            }
            else if (ids is { Length: > 0 })
            {
                fileIds = ids;
            }
            else
            {
                logger.ZLogError($"Provide --ids <id1> [id2 ...] or --all.");
                return;
            }

            try
            {
                var progress = new ConsoleProgressReporter(fileIds.Count, logger);
                await mediator.Send(new DeleteFilesCommand(fileIds, progress), ct);
            }
            catch (OperationCanceledException)
            {
                logger.ZLogWarning($"Deletion cancelled");
            }
            catch (Exception ex)
            {
                logger.ZLogError(ex, $"Deletion failed: {ex.Message}");
            }
        });

        return command;
    }
}