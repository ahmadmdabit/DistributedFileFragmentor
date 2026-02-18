using System.CommandLine;
using DistributedFileFragmentor.Application.Features.Deletion;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZLogger;

namespace DistributedFileFragmentor.Console.Commands;

internal static class DeleteCommand
{
    public static Command GetCommand(IServiceProvider services)
    {
        var command = new Command("delete", "Deletes a file and all its associated chunks from storage.");

        var idOption = new Option<Guid>("--id", "-i")
        {
            Description = "The unique identifier of the file to delete.",
            Required = true
        };

        command.Add(idOption);

        command.SetAction(async (parseResult, ct) =>
        {
            var fileId = parseResult.GetValue(idOption);
            var mediator = services.GetRequiredService<IMediator>();
            var logger = services.GetRequiredService<ILogger<Program>>();

            try
            {
                logger.ZLogInformation($"Initiating deletion for file ID: {fileId}");
                var result = await mediator.Send(new DeleteFileCommand(fileId), ct);

                if (result.Success)
                {
                    logger.ZLogInformation($"SUCCESS: Deleted {result.ChunksDeleted} chunks for file {result.FileId}");
                }
                else
                {
                    logger.ZLogError($"FAILED: {result.ErrorMessage}");
                }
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
