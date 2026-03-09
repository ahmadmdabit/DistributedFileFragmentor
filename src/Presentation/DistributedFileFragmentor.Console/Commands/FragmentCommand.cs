using System.CommandLine;

using DistributedFileFragmentor.Application.Features.FileOperations.Fragmentation;
using DistributedFileFragmentor.Console.Services;

using Mediator;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Console.Commands;

/// <summary>
/// Handles single file fragmentation command for the CLI.
/// Fragments a large file into smaller chunks and returns the file ID.
/// </summary>
internal static class FragmentCommand
{
    /// <summary>
    /// Gets the fragment command for the CLI.
    /// </summary>
    /// <param name="services">Service provider for dependency injection.</param>
    /// <returns>A configured <see cref="Command"/> instance for file fragmentation.</returns>
    public static Command GetCommand(IServiceProvider services)
    {
        var command = new Command("fragment", "Fragments a large file into smaller chunks.");

        var filesOption = new Option<string[]>("--files", "-f")
        {
            Description = "One or more file paths to fragment.",
            Required = true,
            AllowMultipleArgumentsPerToken = true
        };

        command.Add(filesOption);

        command.SetAction(async (parseResult, ct) =>
        {
            var files = parseResult.GetValue(filesOption)!;
            var mediator = services.GetRequiredService<IMediator>();
            var logger = services.GetRequiredService<ILogger<Program>>();

            try
            {
                var progress = new ConsoleProgressReporter(files.Length, logger);
                await mediator.Send(new FragmentFilesCommand(files, progress), ct);
            }
            catch (OperationCanceledException)
            {
                logger.ZLogWarning($"Fragmentation cancelled");
            }
            catch (Exception ex)
            {
                logger.ZLogError(ex, $"Fragmentation failed: {ex.Message}");
            }
        });

        return command;
    }
}