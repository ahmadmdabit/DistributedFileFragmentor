using System.CommandLine;
using DistributedFileFragmentor.Application.Features.Maintenance;
using DistributedFileFragmentor.Domain.Enums;

using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZLogger;

namespace DistributedFileFragmentor.Console.Commands;

/// <summary>
/// CLI command wrapper for orphaned chunk cleanup.
/// Delegates business logic to the Application layer via CQRS.
/// </summary>
internal static class CleanupCommand
{
    /// <summary>
    /// Gets the cleanup command for the CLI.
    /// </summary>
    /// <param name="services">Service provider for dependency injection.</param>
    /// <returns>A configured <see cref="Command"/> instance for orphaned chunk cleanup.</returns>
    public static Command GetCommand(IServiceProvider services)
    {
        var command = new Command("cleanup", "Remove orphaned chunks from storage providers.");

        var dryRunOption = new Option<bool>("--dry-run")
        {
            Description = "Preview orphaned chunks without deleting them.",
            Required = false
        };

        var providerOption = new Option<string?>("--provider", "-p")
        {
            Description = "Limit cleanup to specific provider (e.g., 'FileSystem', 'Database').",
            Required = false
        };

        command.Add(dryRunOption);
        command.Add(providerOption);

        command.SetAction(async (parseResult, ct) =>
        {
            var dryRun = parseResult.GetValue(dryRunOption);
            var provider = parseResult.GetValue(providerOption);

            var mediator = services.GetRequiredService<IMediator>();
            var logger = services.GetRequiredService<ILogger<Program>>();

            try
            {
                logger.ZLogInformation($"Initiating cleanup operation (Dry Run: {dryRun})");

                if (!Enum.TryParse<StorageProviderType>(provider, ignoreCase: true, out var providerEnum))
                {
                    if (!string.IsNullOrWhiteSpace(provider))
                    {
                        logger.ZLogWarning($"Invalid provider '{provider}'. Valid options: FileSystem, Database. Processing all providers.");
                    }
                    providerEnum = StorageProviderType.Unknown;
                }
                else if (providerEnum != StorageProviderType.Unknown)
                {
                    logger.ZLogInformation($"Filtering cleanup to provider: {providerEnum}");
                }

                // Create progress reporter for long-running operations
                var progress = new Services.SimpleProgressReporter(logger);

                var cleanupCommand = new CleanupOrphanedChunksCommand(dryRun, providerEnum, progress);
                var result = await mediator.Send(cleanupCommand, ct);

                // Render results
                if (dryRun)
                {
                    logger.ZLogInformation($"Dry run completed. Found {result.TotalOrphaned} orphaned chunk(s).");
                    if (result.TotalOrphaned > 0)
                    {
                        logger.ZLogInformation($"Run without --dry-run to delete them.");
                    }
                }
                else
                {
                    logger.ZLogInformation($"Cleanup completed. Deleted {result.TotalDeleted} orphaned chunk(s).");
                }

                // Show per-provider breakdown (all providers, including failures)
                foreach (var providerResult in result.ProviderResults)
                {
                    if (providerResult.HasError)
                    {
                        logger.ZLogError($"  {providerResult.ProviderType}: ERROR - {providerResult.ErrorMessage}");
                    }
                    else if (providerResult.FailedCount > 0)
                    {
                        logger.ZLogWarning($"  {providerResult.ProviderType}: {providerResult.DeletedCount} deleted, {providerResult.FailedCount} FAILED");
                    }
                    else if (providerResult.OrphanedCount > 0)
                    {
                        logger.ZLogInformation($"  {providerResult.ProviderType}: {providerResult.OrphanedCount} orphaned, {providerResult.DeletedCount} deleted");
                    }
                    else
                    {
                        logger.ZLogInformation($"  {providerResult.ProviderType}: No orphaned chunks found");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                logger.ZLogWarning($"Cleanup operation cancelled");
            }
            catch (Exception ex)
            {
                logger.ZLogError(ex, $"Cleanup failed: {ex.Message}");
            }
        });

        return command;
    }
}
