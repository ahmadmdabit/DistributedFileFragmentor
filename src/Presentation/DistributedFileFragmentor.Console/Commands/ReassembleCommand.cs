using System.CommandLine;

using DistributedFileFragmentor.Application.Features.Reassembly;

using Mediator;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Console.Commands;

/// <summary>
/// Single file reassembly command handler.
/// Reassembles chunks into the original file.
/// </summary>
internal static class ReassembleCommand
{
    /// <summary>
    /// Gets the reassemble command for the CLI.
    /// </summary>
    /// <param name="services">Service provider for dependency injection.</param>
    /// <returns>Configured command instance.</returns>
    public static Command GetCommand(IServiceProvider services)
    {
        var command = new Command("reassemble", "Reassembles chunks into the original file.");

        var idOption = new Option<Guid>("--id", "-id")
        {
            Description = "The unique FileId.",
            Required = true
        };

        var outputOption = new Option<string>("--output", "-o")
        {
            Description = "Destination path.",
            Required = true
        };

        command.Add(idOption);
        command.Add(outputOption);

        command.SetAction(async (parseResult, ct) =>
        {
            var id = parseResult.GetValue(idOption);
            var output = parseResult.GetValue(outputOption);

            var mediator = services.GetRequiredService<IMediator>();
            var logger = services.GetRequiredService<ILogger<Program>>();

            try
            {
                await mediator.Send(new ReassembleFileCommand(id, output!), ct);
                logger.ZLogInformation($"SUCCESS: Reassembled to {output}");
            }
            catch (OperationCanceledException)
            {
                logger.ZLogWarning($"Reassembly cancelled");
            }
            catch (Exception ex)
            {
                logger.ZLogError(ex, $"Reassembly failed: {ex.Message}");
            }
        });

        return command;
    }
}