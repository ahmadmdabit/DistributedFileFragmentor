using System.CommandLine;

using DistributedFileFragmentor.Application.Features.Fragmentation;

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

        // Constructor: (name, params aliases)
        var fileOption = new Option<FileInfo>("--file", "-f")
        {
            Description = "The path to the file to be fragmented.",
            Required = true // In 2.0.3 it is 'Required'
        };

        command.Add(fileOption); // Use .Add()

        // In 2.0.3, use SetAction and extract values from parseResult
        command.SetAction(async (parseResult, ct) =>
        {
            var file = parseResult.GetValue(fileOption);
            var mediator = services.GetRequiredService<IMediator>();
            var logger = services.GetRequiredService<ILogger<Program>>();

            if (file == null) return;

            try
            {
                logger.ZLogInformation($"Initiating fragmentation for: {file.FullName}");
                var fileId = await mediator.Send(new FragmentFileCommand(file.FullName), ct);
                logger.ZLogInformation($"SUCCESS: File ID: {fileId}");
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