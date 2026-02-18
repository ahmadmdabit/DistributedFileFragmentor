using System.CommandLine;
using System.CommandLine.Parsing;

using DistributedFileFragmentor.Console.Services;

using Mediator;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Console.Commands;

/// <summary>
/// Batch file fragmentation command handler.
/// Fragments multiple files into smaller chunks using glob patterns.
/// </summary>
internal static class BatchFragmentCommand
{
    /// <summary>
    /// Gets the batch-fragment command for the CLI.
    /// </summary>
    /// <param name="services">Service provider for dependency injection.</param>
    /// <returns>Configured command instance.</returns>
    public static Command GetCommand(IServiceProvider services)
    {
        var command = new Command("batch-fragment", "Fragments multiple files into smaller chunks.");

        var filesOption = new Option<string[]>("--files", "-f")
        {
            Description = "File paths or glob patterns (e.g., *.txt, file?.dat). Multiple values supported.",
            Required = true,
            AllowMultipleArgumentsPerToken = true
        };

        command.Add(filesOption);

        command.SetAction(async (parseResult, ct) =>
        {
            var patterns = parseResult.GetValue(filesOption);
            var mediator = services.GetRequiredService<IMediator>();
            var logger = services.GetRequiredService<ILogger<Program>>();
            var globResolver = services.GetRequiredService<IGlobPatternResolver>();

            if (patterns == null || !patterns.Any())
            {
                logger.ZLogError($"No file patterns provided.");
                return;
            }

            try
            {
                var filePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                // Use injected resolver service instead of inline logic
                await foreach (var filePath in globResolver.ResolveAsync(patterns, ct).ConfigureAwait(false))
                {
                    filePaths.Add(filePath);
                }

                if (!filePaths.Any())
                {
                    logger.ZLogError($"No files matched the provided patterns.");
                    return;
                }

                logger.ZLogInformation($"Initiating batch fragmentation for {filePaths.Count} files");
                logger.ZLogInformation($"Processing {filePaths.Count} file(s)...");

                var progress = new Services.ConsoleProgressReporter(filePaths.Count, logger);
                var batchCommand = new Application.Features.BatchFragmentation.BatchFragmentCommand(filePaths, progress);

                var result = await mediator.Send(batchCommand, ct).ConfigureAwait(false);

                logger.ZLogInformation($"SUCCESS: Batch fragmentation completed.");
                logger.ZLogInformation($"Successful: {result.SuccessfulFiles.Count}, Failed: {result.FailedFiles.Count}");
                
                if (result.SuccessfulFiles.Any())
                {
                    logger.ZLogInformation($"Successfully fragmented files:");
                    foreach (var (path, fileId) in result.SuccessfulFiles)
                    {
                        logger.ZLogInformation($"  - {path} -> {fileId}");
                    }
                }
                
                if (result.FailedFiles.Any())
                {
                    logger.ZLogWarning($"Failed files:");
                    foreach (var (path, error) in result.FailedFiles)
                    {
                        logger.ZLogWarning($"  - {path}: {error}");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                logger.ZLogWarning($"Batch fragmentation cancelled");
            }
            catch (Exception ex)
            {
                logger.ZLogError(ex, $"Batch fragmentation failed: {ex.Message}");
            }
        });

        return command;
    }
}
