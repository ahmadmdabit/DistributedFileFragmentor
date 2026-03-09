using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;

using DistributedFileFragmentor.Application.Abstractions.Reporting;
using DistributedFileFragmentor.Application.Features.StorageExploration;
using DistributedFileFragmentor.Domain.Enums;

namespace DistributedFileFragmentor.Infrastructure.Reporting;

/// <summary>
/// <para>
/// Generates storage reports in CSV format (RFC 4180 compliant).
/// Produces a manifest file with references to separate CSV files for each section.
/// </para>
/// <para>
/// Performance:
/// - Single shared StringBuilder per artifact (no intermediate string allocations)
/// - Direct Append chains instead of string.Join + array allocation per row
/// - Single-pass CSV escaping with span-based special character detection
/// - Capacity estimation to minimize StringBuilder resizing
/// - Cancellation-aware iteration for large file lists
/// </para>
/// </summary>
public sealed class CsvStorageReporter : IStorageReporter
{
    // Pre-computed constants
    private const char Comma = ',';

    private const char Quote = '"';
    private const char Newline = '\n';
    private const char CarriageReturn = '\r';
    private const string CsvMediaType = "text/csv";
    private const string MarkdownMediaType = "text/markdown";

    // Fix #2: Static readonly SearchValues for zero allocation in hot path
    private static readonly SearchValues<char> CsvSpecialChars = SearchValues.Create([Comma, Quote, Newline, CarriageReturn]);

    // Fix #5: Conservative capacity estimates to minimize StringBuilder resizing
    private const int EstimatedBytesPerProviderRow = 120;

    private const int EstimatedBytesPerFileRow = 200;
    private const int EstimatedManifestSize = 1024;
    private const int EstimatedSummarySize = 256;

    /// <inheritdoc/>
    public StorageReportFormat Format => StorageReportFormat.Csv;

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<ReportArtifact>> GenerateAsync(
        StorageExplorationResult result,
        string baseName,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseName);

        cancellationToken.ThrowIfCancellationRequested();

        var hasFiles = result.FileMetadata is { Count: > 0 };

        // Pre-allocate list with exact capacity
        var artifacts = new List<ReportArtifact>(hasFiles ? 4 : 3);

        // Reuse a single StringBuilder across sections — Clear() between uses
        // avoids repeated allocation/GC of multiple StringBuilders
        var sb = new StringBuilder(EstimatedManifestSize);

        // 1. Manifest
        BuildManifest(sb, result, baseName, hasFiles);
        artifacts.Add(new ReportArtifact("--manifest.md", sb.ToString(), MarkdownMediaType));

        // 2. Providers CSV
        sb.Clear();
        BuildProvidersCsv(sb, result);
        artifacts.Add(new ReportArtifact("--providers.csv", sb.ToString(), CsvMediaType));

        // 3. Summary CSV
        sb.Clear();
        BuildSummaryCsv(sb, result);
        artifacts.Add(new ReportArtifact("--summary.csv", sb.ToString(), CsvMediaType));

        // 4. Files CSV (conditional)
        if (hasFiles)
        {
            sb.Clear();
            BuildFilesCsv(sb, result, cancellationToken);
            artifacts.Add(new ReportArtifact("--files.csv", sb.ToString(), CsvMediaType));
        }

        return new ValueTask<IReadOnlyList<ReportArtifact>>(artifacts);
    }

    /// <summary>
    /// Builds the Markdown manifest directly into the provided StringBuilder.
    /// Uses Append chains instead of string interpolation to avoid intermediate strings.
    /// </summary>
    private static void BuildManifest(
        StringBuilder sb,
        StorageExplorationResult result,
        string baseName,
        bool hasFiles)
    {
        sb.EnsureCapacity(EstimatedManifestSize);

        sb.AppendLine("# Storage Report Manifest")
          .AppendLine()
          .Append("**Generated:** ")
          .Append(result.QueryExecutedAt.ToString("yyyy-MM-dd HH:mm:ss"))
          .AppendLine(" UTC")
          .AppendLine();

        // File references table
        sb.AppendLine("## Report Files")
          .AppendLine()
          .AppendLine("| Section | Filename | Description |")
          .AppendLine("|---------|----------|-------------|")
          .Append("| Providers | `").Append(baseName).AppendLine("_providers.csv` | Storage provider statistics and health status |")
          .Append("| Summary | `").Append(baseName).AppendLine("_summary.csv` | Overall storage metrics |");

        if (hasFiles)
        {
            sb.Append("| Files | `").Append(baseName).AppendLine("_files.csv` | File metadata with IDs for reassembly operations |");
        }

        sb.AppendLine()
          .AppendLine("## Instructions")
          .AppendLine()
          .Append("1. Open `").Append(baseName).AppendLine("_providers.csv` to view provider statistics")
          .Append("2. Open `").Append(baseName).AppendLine("_summary.csv` to view overall metrics");

        if (hasFiles)
        {
            sb.Append("3. Open `").Append(baseName).AppendLine("_files.csv` to view file details and copy File IDs for reassembly");
        }

        sb.AppendLine()
          .AppendLine("## Summary")
          .AppendLine()
          .Append("- **Total Providers:** ").Append(result.Providers.Count).AppendLine()
          .Append("- **Total Chunks:** ").AppendFormattedNumber(result.TotalChunksAcrossAllProviders).AppendLine()
          .Append("- **Total Bytes:** ").AppendFormattedBytes(result.TotalBytesAcrossAllProviders).AppendLine()
          .Append("- **Total Files:** ").Append(result.FileMetadata?.Count ?? 0).AppendLine();
    }

    /// <summary>
    /// Builds the providers CSV directly into the StringBuilder.
    /// Zero array allocations per row — direct Append chains.
    /// </summary>
    private static void BuildProvidersCsv(StringBuilder sb, StorageExplorationResult result)
    {
        sb.EnsureCapacity(80 + (result.Providers.Count * EstimatedBytesPerProviderRow));

        // Header
        sb.AppendLine("Provider,Total Chunks,Total Bytes,Unique Files,Health Status,Last Modified");

        // Rows — direct append, no string[] or string.Join
        foreach (var provider in result.Providers)
        {
            AppendEscapedField(sb, provider.StorageProviderType.ToString());
            sb.Append(Comma);
            sb.Append(provider.TotalChunksStored);
            sb.Append(Comma);
            sb.Append(provider.TotalBytesUsed);
            sb.Append(Comma);
            sb.Append(provider.UniqueFilesReferenced);
            sb.Append(Comma);
            AppendEscapedField(sb, provider.HealthStatus.ToString());
            sb.Append(Comma);
            AppendEscapedField(sb, provider.LastModified.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine();
        }
    }

    /// <summary>
    /// Builds the summary CSV directly into the StringBuilder.
    /// </summary>
    private static void BuildSummaryCsv(StringBuilder sb, StorageExplorationResult result)
    {
        sb.EnsureCapacity(EstimatedSummarySize);

        sb.AppendLine("Metric,Value");

        sb.Append("Report Generated,");
        AppendEscapedField(sb, result.QueryExecutedAt.ToString("yyyy-MM-dd HH:mm:ss UTC"));
        sb.AppendLine();

        sb.Append("Total Providers,").Append(result.Providers.Count).AppendLine();
        sb.Append("Total Chunks,").Append(result.TotalChunksAcrossAllProviders).AppendLine();
        sb.Append("Total Bytes,").Append(result.TotalBytesAcrossAllProviders).AppendLine();
        sb.Append("Total Files,").Append(result.FileMetadata?.Count ?? 0).AppendLine();
    }

    /// <summary>
    /// Builds the file metadata CSV directly into the StringBuilder.
    /// Checks cancellation periodically for large file lists.
    /// </summary>
    private static void BuildFilesCsv(
        StringBuilder sb,
        StorageExplorationResult result,
        CancellationToken cancellationToken)
    {
        var files = result.FileMetadata;
        if (files is not { Count: > 0 })
            return;

        sb.EnsureCapacity(100 + (files.Count * EstimatedBytesPerFileRow));

        // Header
        sb.AppendLine("File ID,Filename,Original Size,Total Chunks,File Hash,Provider Distribution");

        var rowIndex = 0;

        foreach (var file in files)
        {
            // Check cancellation every 500 rows to balance responsiveness vs overhead
            if (++rowIndex % 500 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            // File ID (Guid "D" format never contains special chars — append directly)
            sb.Append(file.FileId.ToString("D"));
            sb.Append(Comma);

            // Filename — may contain commas, quotes, etc.
            AppendEscapedField(sb, file.FileName);
            sb.Append(Comma);

            // Numeric fields — never need escaping
            sb.Append(file.OriginalSize);
            sb.Append(Comma);
            sb.Append(file.TotalChunks);
            sb.Append(Comma);

            // File hash — hex string, never contains special chars
            AppendEscapedField(sb, file.FileHash);
            sb.Append(Comma);

            // Provider distribution — built inline, no LINQ/string.Join allocation
            AppendProviderDistribution(sb, file.ProviderDistribution);
            sb.AppendLine();
        }
    }

    /// <summary>
    /// Appends provider distribution as "Provider1:Count1; Provider2:Count2" directly
    /// into the StringBuilder. Always quoted because it contains semicolons/colons.
    /// Zero intermediate string allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AppendProviderDistribution(
        StringBuilder sb,
        IReadOnlyDictionary<StorageProviderType, int> distribution)
    {
        if (distribution.Count == 0)
        {
            return;
        }

        // Always quote because the distribution format contains colons and semicolons
        sb.Append(Quote);

        var first = true;
        foreach (var kvp in distribution)
        {
            if (!first)
            {
                sb.Append("; ");
            }

            sb.Append(kvp.Key).Append(':').Append(kvp.Value);
            first = false;
        }

        sb.Append(Quote);
    }

    /// <summary>
    /// <para>RFC 4180 compliant CSV field escaping — appends directly to StringBuilder.</para>
    /// <para>
    /// Single-pass scan using IndexOfAny (SIMD-accelerated in .NET 9)
    /// instead of three separate Contains() calls.
    /// </para>
    /// <para>
    /// If escaping needed: wraps in quotes and doubles internal quotes.
    /// If no escaping needed: appends field directly (zero allocation).
    /// </para>
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AppendEscapedField(StringBuilder sb, string? field)
    {
        if (string.IsNullOrEmpty(field))
        {
            return;
        }

        var span = field.AsSpan();

        // Fix #2: Use static SearchValues instance for zero allocation
        if (span.IndexOfAny(CsvSpecialChars) < 0)
        {
            // No special characters — append directly, zero allocation
            sb.Append(field);
            return;
        }

        // Needs quoting — wrap in quotes and double any internal quotes
        sb.Append(Quote);

        // Scan for internal quotes to double them
        var remaining = span;
        int quoteIndex;

        while ((quoteIndex = remaining.IndexOf(Quote)) >= 0)
        {
            // Append everything before the quote
            sb.Append(remaining[..quoteIndex]);
            // Double the quote
            sb.Append(Quote);
            sb.Append(Quote);
            // Move past the quote
            remaining = remaining[(quoteIndex + 1)..];
        }

        // Append anything remaining after the last quote
        sb.Append(remaining);

        sb.Append(Quote);
    }
}