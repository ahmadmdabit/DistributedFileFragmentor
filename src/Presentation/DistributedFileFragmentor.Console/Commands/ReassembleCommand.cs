using System.CommandLine;

using DistributedFileFragmentor.Application.Abstractions.Data;
using DistributedFileFragmentor.Application.Features.FileOperations.Reassembly;
using DistributedFileFragmentor.Console.Services;

using Mediator;

using Microsoft.EntityFrameworkCore;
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
        var command = new Command("reassemble", "Reassembles one or more files from their chunks.");

        var idsOption = new Option<Guid[]>("--ids", "-id")
        {
            Description = "One or more file IDs to reassemble.",
            Required = true,
            AllowMultipleArgumentsPerToken = true
        };
        var outputOption = new Option<string>("--output", "-o")
        {
            Description = "Output file path (single ID) or output directory (multiple IDs).",
            Required = true
        };
        command.Add(idsOption);
        command.Add(outputOption);

        command.SetAction(async (parseResult, ct) =>
        {
            var ids = parseResult.GetValue(idsOption)!;
            var output = parseResult.GetValue(outputOption)!;

            var mediator = services.GetRequiredService<IMediator>();
            var logger = services.GetRequiredService<ILogger<Program>>();

            IReadOnlyList<ReassemblyRequest> requests;
            if (ids.Length == 1)
            {
                requests = [new ReassemblyRequest(ids[0], output)];
            }
            else
            {
                Directory.CreateDirectory(output);
                await using var scope = services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
                var metadata = await db.FileMetadata
                    .AsNoTracking()
                    .Where(f => ids.Contains(f.Id))
                    .Select(f => new { f.Id, f.OriginalFileName })
                    .ToListAsync(ct);

                requests = ids.Select(id =>
                {
                    var meta = metadata.FirstOrDefault(m => m.Id == id);
                    return new ReassemblyRequest(id, Path.Combine(output, meta?.OriginalFileName ?? $"reassembled_{id}"));
                }).ToArray();
            }

            try
            {
                var progress = new ConsoleProgressReporter(ids.Length, logger);
                await mediator.Send(new ReassembleFilesCommand(requests, progress), ct);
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