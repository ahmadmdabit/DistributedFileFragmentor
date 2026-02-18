using System.CommandLine;
using System.CommandLine.Parsing;

using DistributedFileFragmentor.Application.Abstractions.Data;
using DistributedFileFragmentor.Console.Services;

using Mediator;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Console.Commands;

/// <summary>
/// Batch file reassembly command handler.
/// Reassembles multiple files from their chunks.
/// </summary>
internal static class BatchReassembleCommand
{
    /// <summary>
    /// Gets the batch-reassemble command for the CLI.
    /// </summary>
    /// <param name="services">Service provider for dependency injection.</param>
    /// <returns>Configured command instance.</returns>
    public static Command GetCommand(IServiceProvider services)
    {
        var command = new Command("batch-reassemble", "Reassembles multiple files from their chunks.");

        var idsOption = new Option<Guid[]>("--ids", "-id")
        {
            Description = "File IDs to reassemble. Multiple values supported.",
            Required = true,
            AllowMultipleArgumentsPerToken = true
        };

        var outputDirOption = new Option<string>("--output-dir", "-o")
        {
            Description = "Output directory for reassembled files.",
            Required = true
        };

        command.Add(idsOption);
        command.Add(outputDirOption);

        command.SetAction(async (parseResult, ct) =>
        {
            var ids = parseResult.GetValue(idsOption);
            var outputDir = parseResult.GetValue(outputDirOption);

            var mediator = services.GetRequiredService<IMediator>();
            var logger = services.GetRequiredService<ILogger<Program>>();
            var validator = services.GetRequiredService<IFilePathValidator>();

            if (ids == null || !ids.Any())
            {
                logger.ZLogError($"No file IDs provided.");
                return;
            }

            if (string.IsNullOrWhiteSpace(outputDir))
            {
                logger.ZLogError($"Output directory is required.");
                return;
            }

            // Validate output directory path for security
            var outputValidation = validator.ValidatePath(outputDir);
            if (!outputValidation.IsValid)
            {
                logger.ZLogError($"Invalid output directory: {outputValidation.ErrorMessage}");
                return;
            }

            try
            {
                // Create directory FIRST, then validate AFTER to eliminate TOCTOU race window
                Directory.CreateDirectory(outputDir);
                
                // Validate after creation to catch symlink attacks
                var postCreateValidation = validator.ValidatePath(outputDir);
                if (!postCreateValidation.IsValid)
                {
                    try { Directory.Delete(outputDir, recursive: true); } catch { }
                    logger.ZLogError($"Security violation detected: {postCreateValidation.ErrorMessage}");
                    return;
                }

                logger.ZLogInformation($"Output directory: {outputDir}");
                logger.ZLogInformation($"Initiating batch reassembly for {ids.Length} files");
                logger.ZLogInformation($"Processing {ids.Length} file(s)...");

                // Query database for original filenames
                using var scope = services.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
                
                var fileMetadata = await dbContext.FileMetadata
                    .Where(f => ids.Contains(f.Id))
                    .Select(f => new { f.Id, f.OriginalFileName })
                    .ToListAsync(ct)
                    .ConfigureAwait(false);

                // Build reassembly requests with original filenames
                var requests = new List<(Guid, string)>(ids.Length);
                foreach (var id in ids)
                {
                    var metadata = fileMetadata.FirstOrDefault(m => m.Id == id);
                    var fileName = metadata?.OriginalFileName ?? $"reassembled_{id}";
                    requests.Add((id, Path.Combine(outputDir, fileName)));
                }

                var progress = new ConsoleProgressReporter(ids.Length, logger);
                var batchCommand = new Application.Features.BatchReassembly.BatchReassembleCommand(requests, progress);

                await mediator.Send(batchCommand, ct).ConfigureAwait(false);

                logger.ZLogInformation($"SUCCESS: Batch reassembly completed to {outputDir}");
            }
            catch (OperationCanceledException)
            {
                logger.ZLogWarning($"Batch reassembly cancelled");
            }
            catch (Exception ex)
            {
                logger.ZLogError(ex, $"Batch reassembly failed: {ex.Message}");
            }
        });

        return command;
    }
}
