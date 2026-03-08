using System.CommandLine;
using DistributedFileFragmentor.Application.Abstractions.Reporting;
using DistributedFileFragmentor.Application.Features.StorageExploration;
using DistributedFileFragmentor.Domain.Enums;

using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZLogger;

namespace DistributedFileFragmentor.Console.Commands;

/// <summary>
/// Unified command for storage exploration and reporting.
/// Handles both interactive console display and file-based reporting via strategy pattern.
/// </summary>
internal static class StorageInsightsCommand
{
    /// <summary>
    /// Gets the storage insights command for the CLI.
    /// </summary>
    /// <param name="services">Service provider for dependency injection.</param>
    /// <returns>A configured <see cref="Command"/> instance.</returns>
    public static Command GetCommand(IServiceProvider services)
    {
        var command = new Command("storage-insights", "Explore storage state or generate reports.");
        command.Aliases.Add("insights"); // Short alias

        var providerOption = new Option<string?>("--provider", "-p")
        {
            Description = "Filter by storage provider key (e.g., 'FileSystem', 'Database').",
            Required = false
        };

        var formatOption = new Option<string>("--format", "-f")
        {
            Description = "Output format: 'console' (default), 'json', 'csv', 'markdown'.",
            Required = false
        };
        formatOption.DefaultValueFactory = _ => "console";

        var outputOption = new Option<string?>("--output", "-o")
        {
            Description = "Output file path (required for non-console formats).",
            Required = false
        };

        var detailedOption = new Option<bool>("--detailed")
        {
            Description = "Include file-level metadata (Console only).",
            Required = false
        };

        var debugOption = new Option<bool>("--debug", "-d")
        {
            Description = "Include debug statistics (Console only).",
            Required = false
        };

        command.Add(providerOption);
        command.Add(formatOption);
        command.Add(outputOption);
        command.Add(detailedOption);
        command.Add(debugOption);

        command.SetAction(async (parseResult, ct) =>
        {
            var provider = parseResult.GetValue(providerOption);
            var format = parseResult.GetValue(formatOption)?.ToLowerInvariant() ?? "console";
            var output = parseResult.GetValue(outputOption);
            var detailed = parseResult.GetValue(detailedOption);
            var debug = parseResult.GetValue(debugOption);

            var mediator = services.GetRequiredService<IMediator>();
            var logger = services.GetRequiredService<ILogger<Program>>();
            var reporters = services.GetServices<IStorageReporter>();

            try
            {
                logger.ZLogInformation($"Retrieving storage insights. Format: {format}, Provider: {(provider ?? "All")}");

                if (!Enum.TryParse<StorageProviderType>(provider, out var providerEnum))
                {
                    provider = null;
                    providerEnum = StorageProviderType.Unknown;
                }

                if (!Enum.TryParse<StorageReportFormat>(format, ignoreCase: true, out var formatEnum))
                {
                    format = "console";
                    formatEnum = StorageReportFormat.Console;
                }

                // 1. Retrieve Data (Application Layer)
                var query = new GetStorageStateQuery(providerEnum);
                var result = await mediator.Send(query, ct).ConfigureAwait(false);

                // 2. Select View Strategy (Presentation Layer)
                if (formatEnum == StorageReportFormat.Console)
                {
                    RenderConsoleView(result, detailed, debug, logger);
                }
                else
                {
                    await RenderReportViewAsync(result, formatEnum, output, reporters, logger, ct);
                }
            }
            catch (OperationCanceledException)
            {
                logger.ZLogWarning($"Operation cancelled");
            }
            catch (Exception ex)
            {
                logger.ZLogError(ex, $"Failed to retrieve storage insights: {ex.Message}");
            }
        });

        return command;
    }

    /// <summary>
    /// Renders the storage state to the console using structured logging.
    /// </summary>
    private static void RenderConsoleView(
        StorageExplorationResult result,
        bool detailed,
        bool debug,
        ILogger logger)
    {
        logger.ZLogInformation($"Storage State Report - {result.QueryExecutedAt:yyyy-MM-dd HH:mm:ss UTC}");
        logger.ZLogInformation($"Total Providers: {result.Providers.Count}");
        logger.ZLogInformation($"Total Chunks: {result.TotalChunksAcrossAllProviders:N0}");
        logger.ZLogInformation($"Total Bytes: {FormatBytes(result.TotalBytesAcrossAllProviders)}");
        logger.ZLogInformation($"");

        // Provider Table
        var header = FormatTableRow("Provider", "Chunks", "Size", "Files", "Health", "Last Modified");
        logger.ZLogInformation($"{header}");
        logger.ZLogInformation($"{new string('-', header.Length)}");

        foreach (var p in result.Providers)
        {
            logger.ZLogInformation($"{FormatTableRow(p.StorageProviderType.ToString(), p.TotalChunksStored.ToString("N0"), FormatBytes(p.TotalBytesUsed), p.UniqueFilesReferenced.ToString("N0"), p.HealthStatus.ToString(), p.LastModified.ToString("yyyy-MM-dd HH:mm:ss"))}");
        }

        if (detailed && result.FileMetadata != null)
        {
            logger.ZLogInformation($"");
            logger.ZLogInformation($"File Metadata Details");
            logger.ZLogInformation($"");
            var fileHeader = FormatFileMetadataRow("File ID", "Filename", "Size", "Chunks", "Hash (16)", "Distribution");
            logger.ZLogInformation($"{fileHeader}");
            logger.ZLogInformation($"{new string('-', fileHeader.Length)}");

            foreach (var f in result.FileMetadata)
            {
                var hash = f.FileHash.Length > 16 ? f.FileHash[..16] : f.FileHash;
                var dist = string.Join(", ", f.ProviderDistribution.Select(k => $"{k.Key}:{k.Value}"));
                logger.ZLogInformation($"{FormatFileMetadataRow(f.FileId.ToString("D")[..8], f.FileName, FormatBytes(f.OriginalSize), f.TotalChunks.ToString(), hash, dist)}");
            }
        }

        if (debug && result.DebugInfo != null)
        {
            logger.ZLogInformation($"");
            logger.ZLogInformation($"Debug Information");
            foreach (var (key, info) in result.DebugInfo)
            {
                logger.ZLogInformation($"  Provider: {key}");
                logger.ZLogInformation($"    Avg Chunk: {FormatBytes(info.AverageChunkSize)}");
                logger.ZLogInformation($"    Largest: {FormatBytes(info.LargestChunk)}");
            }
        }
    }

    /// <summary>
    /// Renders the storage state to files using the selected reporter strategy.
    /// </summary>
    private static async Task RenderReportViewAsync(
        StorageExplorationResult result,
        StorageReportFormat format,
        string? outputPath,
        IEnumerable<IStorageReporter> reporters,
        ILogger logger,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new InvalidOperationException("Output path is required for file-based reporting.");
        }

        var reporter = reporters.FirstOrDefault(r => r.Format == format);
        if (reporter == null)
        {
            throw new InvalidOperationException($"No reporter found for format '{format}'. Available: {string.Join(", ", reporters.Select(r => r.Format))}");
        }

        var baseName = Path.GetFileNameWithoutExtension(outputPath);
        var directory = Path.GetDirectoryName(outputPath);
        if (string.IsNullOrEmpty(directory)) directory = Directory.GetCurrentDirectory();

        // Validate directory writability before attempting writes
        try
        {
            Directory.CreateDirectory(directory);
            
            // Verify directory exists and is writable
            if (!Directory.Exists(directory))
            {
                throw new InvalidOperationException($"Failed to create or access directory: {directory}");
            }
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException($"Cannot access output directory '{directory}': {ex.Message}", ex);
        }

        // Generate artifacts
        var artifacts = await reporter.GenerateAsync(result, baseName, ct);

        var failedFiles = new List<(string Path, string Error)>();

        foreach (var artifact in artifacts)
        {
            // If suffix is empty, use the exact output path provided by user
            // If suffix exists, append it to the base name
            string finalPath;
            if (string.IsNullOrEmpty(artifact.FileNameSuffix))
            {
                finalPath = outputPath;
            }
            else
            {
                finalPath = Path.Combine(directory, $"{baseName}{artifact.FileNameSuffix}");
            }

            try
            {
                // Validate artifact content before write
                if (string.IsNullOrEmpty(artifact.Content))
                {
                    logger.ZLogWarning($"Artifact for '{finalPath}' has empty content. Skipping write.");
                    failedFiles.Add((finalPath, "Empty content"));
                    continue;
                }

                await File.WriteAllTextAsync(finalPath, artifact.Content, ct);
                logger.ZLogInformation($"Generated: {finalPath}");
            }
            catch (UnauthorizedAccessException ex)
            {
                var errorMsg = $"Permission denied writing to '{finalPath}': {ex.Message}";
                logger.ZLogError(ex, $"Permission denied writing to '{finalPath}': {ex.Message}");
                failedFiles.Add((finalPath, errorMsg));
            }
            catch (DirectoryNotFoundException ex)
            {
                var errorMsg = $"Directory not found for '{finalPath}': {ex.Message}";
                logger.ZLogError(ex, $"Directory not found for '{finalPath}': {ex.Message}");
                failedFiles.Add((finalPath, errorMsg));
            }
            catch (IOException ex)
            {
                var errorMsg = $"I/O error writing to '{finalPath}': {ex.Message}";
                logger.ZLogError(ex, $"I/O error writing to '{finalPath}': {ex.Message}");
                failedFiles.Add((finalPath, errorMsg));
            }
            catch (Exception ex)
            {
                var errorMsg = $"Unexpected error writing to '{finalPath}': {ex.Message}";
                logger.ZLogError(ex, $"Unexpected error writing to '{finalPath}': {ex.Message}");
                failedFiles.Add((finalPath, errorMsg));
            }
        }

        if (failedFiles.Count > 0)
        {
            var failureDetails = string.Join("; ", failedFiles.Select(f => $"{f.Path} ({f.Error})"));
            throw new InvalidOperationException($"Report generation completed with {failedFiles.Count} file write failure(s): {failureDetails}");
        }

        logger.ZLogInformation($"Report generation completed successfully.");
    }

    private static string FormatTableRow(string c1, string c2, string c3, string c4, string c5, string c6)
    {
        return $"{c1,-15} | {c2,12} | {c3,15} | {c4,10} | {c5,-12} | {c6,-20}";
    }

    private static string FormatFileMetadataRow(string c1, string c2, string c3, string c4, string c5, string c6)
    {
        var truncC2 = c2.Length > 35 ? c2[..32] + "..." : c2;
        var truncC6 = c6.Length > 35 ? c6[..32] + "..." : c6;
        return $"{c1,-10} | {truncC2,-35} | {c3,14} | {c4,8} | {c5,-18} | {truncC6,-35}";
    }

    private static string FormatBytes(long bytes)
    {
        const long kb = 1024;
        const long mb = kb * 1024;
        const long gb = mb * 1024;
        return bytes switch
        {
            >= gb => $"{bytes / (double)gb:F2} GB",
            >= mb => $"{bytes / (double)mb:F2} MB",
            >= kb => $"{bytes / (double)kb:F2} KB",
            _ => $"{bytes} B"
        };
    }
}