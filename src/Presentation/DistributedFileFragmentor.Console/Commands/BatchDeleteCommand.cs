using System.CommandLine;
using DistributedFileFragmentor.Application.Features.BatchDeletion;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZLogger;

namespace DistributedFileFragmentor.Console.Commands;

internal static class BatchDeleteCommand
{
    /// <summary>
    /// Gets the batch-delete command for the CLI.
    /// </summary>
    /// <param name="services">Service provider for dependency injection.</param>
    /// <returns>Configured command instance.</returns>
    public static Command GetCommand(IServiceProvider services)
    {
        var command = new Command("batch-delete", "Deletes multiple files and their chunks from storage.");

        var idsOption = new Option<Guid[]>("--ids", "-id")
        {
            Description = "File IDs to delete. Multiple values supported.",
            AllowMultipleArgumentsPerToken = true
        };

        var allOption = new Option<bool>("--all", "-a")
        {
            Description = "Delete ALL files from storage (use with caution).",
            Required = false
        };

        command.Add(idsOption);
        command.Add(allOption);

        command.SetAction(async (parseResult, ct) =>
        {
            var ids = parseResult.GetValue(idsOption);
            var deleteAll = parseResult.GetValue(allOption);

            var mediator = services.GetRequiredService<IMediator>();
            var logger = services.GetRequiredService<ILogger<Program>>();

            // Validate mutual exclusivity
            if (deleteAll && (ids != null && ids.Length > 0))
            {
                logger.ZLogError($"Cannot use both --ids and --all options together.");
                return;
            }

            if (!deleteAll && (ids == null || ids.Length == 0))
            {
                logger.ZLogError($"Either --ids or --all option is required.");
                return;
            }

            try
            {
                IEnumerable<Guid> fileIds;

                if (deleteAll)
                {
                    // Query all file IDs from database
                    logger.ZLogWarning($"WARNING: This will delete ALL files from storage!");
                    System.Console.Write("Type 'DELETE ALL' to confirm: ");
                    var confirmation = System.Console.ReadLine();

                    if (confirmation != "DELETE ALL")
                    {
                        logger.ZLogInformation($"Batch deletion cancelled.");
                        return;
                    }

                    // Get all file IDs from database
                    // Note: This requires access to IAppDbContext - injected via services
                    var dbContext = services.GetRequiredService<DistributedFileFragmentor.Application.Abstractions.Data.IAppDbContext>();
                    fileIds = await dbContext.FileMetadata
                        .AsNoTracking()
                        .Select(f => f.Id)
                        .ToListAsync(ct);

                    if (!fileIds.Any())
                    {
                        logger.ZLogInformation($"No files found in storage.");
                        return;
                    }

                    logger.ZLogInformation($"Confirmed: Deleting {fileIds.Count()} files from storage.");
                }
                else
                {
                    fileIds = ids!;
                }

                logger.ZLogInformation($"Initiating batch deletion for {fileIds.Count()} files");
                logger.ZLogInformation($"Processing {fileIds.Count()} file(s)...");

                var progress = new Services.ConsoleProgressReporter(fileIds.Count(), logger);
                var batchCommand = new Application.Features.BatchDeletion.BatchDeleteCommand(fileIds, progress);

                var result = await mediator.Send(batchCommand, ct);

                logger.ZLogInformation($"Batch deletion completed:");
                logger.ZLogInformation($"  Total: {result.TotalFiles}");
                logger.ZLogInformation($"  Successful: {result.SuccessCount}");
                logger.ZLogInformation($"  Failed: {result.FailureCount}");
                logger.ZLogInformation($"  Chunks Deleted: {result.TotalChunksDeleted}");
            }
            catch (OperationCanceledException)
            {
                logger.ZLogWarning($"Batch deletion cancelled.");
            }
            catch (Exception ex)
            {
                logger.ZLogError(ex, $"Batch deletion failed: {ex.Message}");
            }
        });

        return command;
    }
}
