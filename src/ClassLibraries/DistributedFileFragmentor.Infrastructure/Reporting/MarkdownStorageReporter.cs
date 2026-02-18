using System.Text;

using DistributedFileFragmentor.Application.Abstractions.Reporting;
using DistributedFileFragmentor.Application.Features.StorageExploration;
using DistributedFileFragmentor.Domain.Enums;

namespace DistributedFileFragmentor.Infrastructure.Reporting;

/// <summary>
/// <para>Generates storage reports in Markdown format.</para>
/// <para>
/// Performance:
/// - Synchronous ValueTask (no async state machine — no awaits needed)
/// - Direct Append chains (no intermediate string allocations per row)
/// - In-place Markdown escaping and byte formatting via StringBuilder extensions
/// - Capacity pre-estimation to minimize StringBuilder resizing
/// - Cancellation-aware iteration for large file lists
/// </para>
/// </summary>
public sealed class MarkdownStorageReporter : IStorageReporter
{
    private const int EstimatedHeaderSize = 512;
    private const int EstimatedBytesPerProviderRow = 120;
    private const int EstimatedBytesPerFileRow = 180;
    
    // Fix #8: Explicit constant for hash preview length (reasonable default for readability)
    private const int HashPreviewLength = 16;
    
    private const string MarkdownMediaType = "text/markdown";

    /// <inheritdoc/>
    public StorageReportFormat Format => StorageReportFormat.Markdown;

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<ReportArtifact>> GenerateAsync(
        StorageExplorationResult result,
        string baseName,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);

        cancellationToken.ThrowIfCancellationRequested();

        var hasFiles = result.FileMetadata is { Count: > 0 };

        // Estimate capacity to avoid StringBuilder resizing
        var estimatedSize = EstimatedHeaderSize
            + (result.Providers.Count * EstimatedBytesPerProviderRow)
            + (hasFiles ? result.FileMetadata!.Count * EstimatedBytesPerFileRow : 0);

        var sb = new StringBuilder(estimatedSize);

        BuildHeader(sb, result);
        BuildSummary(sb, result);
        BuildProviders(sb, result);

        if (hasFiles)
        {
            BuildFileMetadata(sb, result, cancellationToken);
        }

        var artifact = new ReportArtifact("", sb.ToString(), MarkdownMediaType);

        return new ValueTask<IReadOnlyList<ReportArtifact>>([artifact]);
    }

    private static void BuildHeader(StringBuilder sb, StorageExplorationResult result)
    {
        sb.AppendLine("# Storage Exploration Report")
          .AppendLine()
          .Append("**Generated:** ")
          .Append(result.QueryExecutedAt.ToString("yyyy-MM-dd HH:mm:ss"))
          .AppendLine(" UTC")
          .AppendLine();
    }

    private static void BuildSummary(StringBuilder sb, StorageExplorationResult result)
    {
        sb.AppendLine("## Summary")
          .AppendLine()
          .Append("- **Total Providers:** ").Append(result.Providers.Count).AppendLine()
          .Append("- **Total Chunks:** ").AppendFormattedNumber(result.TotalChunksAcrossAllProviders).AppendLine()
          .Append("- **Total Bytes:** ").AppendFormattedBytes(result.TotalBytesAcrossAllProviders).AppendLine()
          .AppendLine();
    }

    private static void BuildProviders(StringBuilder sb, StorageExplorationResult result)
    {
        sb.AppendLine("## Storage Providers")
          .AppendLine()
          .AppendLine("| Provider | Chunks | Size | Files | Health | Last Modified |")
          .AppendLine("|----------|--------|------|-------|--------|---------------|");

        foreach (var provider in result.Providers)
        {
            sb.Append("| ");
            sb.AppendEscapedMarkdownCell(provider.StorageProviderType.ToString());
            sb.Append(" | ");
            sb.AppendFormattedNumber(provider.TotalChunksStored);
            sb.Append(" | ");
            sb.AppendFormattedBytes(provider.TotalBytesUsed);
            sb.Append(" | ");
            sb.AppendFormattedNumber(provider.UniqueFilesReferenced);
            sb.Append(" | ");
            sb.Append(provider.HealthStatus.ToString());
            sb.Append(" | ");
            sb.Append(provider.LastModified.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine(" |");
        }

        sb.AppendLine();
    }

    private static void BuildFileMetadata(
        StringBuilder sb,
        StorageExplorationResult result,
        CancellationToken cancellationToken)
    {
        var files = result.FileMetadata;
        if (files is not { Count: > 0 })
            return;

        sb.AppendLine("## File Metadata")
          .AppendLine()
          .AppendLine("| Filename | Original Size | Chunks | Hash | Provider Distribution |")
          .AppendLine("|----------|---------------|--------|------|----------------------|");

        var rowIndex = 0;

        foreach (var file in files)
        {
            if (++rowIndex % 500 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            sb.Append("| ");
            sb.AppendEscapedMarkdownCell(file.FileName);
            sb.Append(" | ");
            sb.AppendFormattedBytes(file.OriginalSize);
            sb.Append(" | ");
            sb.AppendFormattedNumber(file.TotalChunks);
            sb.Append(" | `");

            // Hash preview — append directly from span, no Substring allocation
            var hashLength = Math.Min(file.FileHash.Length, HashPreviewLength);
            sb.Append(file.FileHash.AsSpan(0, hashLength));

            sb.Append("` | ");

            // Provider distribution — inline, no LINQ/string.Join
            sb.AppendProviderDistribution(file.ProviderDistribution);
            sb.AppendLine(" |");
        }

        sb.AppendLine();
    }
}
