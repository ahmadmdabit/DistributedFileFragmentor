using System.Runtime.CompilerServices;
using System.Text;

using DistributedFileFragmentor.Domain.Enums;

namespace DistributedFileFragmentor.Infrastructure.Reporting;

/// <summary>
/// StringBuilder extensions for zero-allocation Markdown and formatting operations.
/// Shared across Markdown and CSV reporters to avoid duplication.
/// </summary>
internal static class StringBuilderReportExtensions
{
    private const long KB = 1024L;
    private const long MB = KB * 1024;
    private const long GB = MB * 1024;
    private const long TB = GB * 1024;

    /// <summary>
    /// Appends a number with thousands separator formatting directly to StringBuilder.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static StringBuilder AppendFormattedNumber(this StringBuilder sb, long value)
    {
        return sb.Append(value.ToString("N0"));
    }

    /// <summary>
    /// Formats bytes to human-readable format, appending directly to StringBuilder.
    /// Zero intermediate string allocation beyond the numeric format.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static StringBuilder AppendFormattedBytes(this StringBuilder sb, long bytes)
    {
        return bytes switch
        {
            >= TB => sb.Append((bytes / (double)TB).ToString("F2")).Append(" TB"),
            >= GB => sb.Append((bytes / (double)GB).ToString("F2")).Append(" GB"),
            >= MB => sb.Append((bytes / (double)MB).ToString("F2")).Append(" MB"),
            >= KB => sb.Append((bytes / (double)KB).ToString("F2")).Append(" KB"),
            _ => sb.Append(bytes).Append(" B")
        };
    }

    /// <summary>
    /// <para>Escapes Markdown table cell content and appends directly to StringBuilder.</para>
    /// <para>
    /// Handles:
    /// - Pipe characters (|) → (\|) — breaks table structure
    /// - Newlines (\n, \r) → space — breaks table rows
    /// </para>
    /// <para>
    /// Single-pass scan using IndexOfAny (SIMD-accelerated in .NET 9).
    /// Zero allocation when no escaping is needed.
    /// </para>
    /// </summary>
    public static StringBuilder AppendEscapedMarkdownCell(this StringBuilder sb, string? cell)
    {
        if (string.IsNullOrEmpty(cell))
            return sb;

        var span = cell.AsSpan();

        // Fast path: no special characters — append directly
        if (span.IndexOfAny('|', '\n', '\r') < 0)
        {
            return sb.Append(cell);
        }

        // Slow path: escape character by character
        // Only entered when special chars are present (rare for most fields)
        foreach (var c in span)
        {
            switch (c)
            {
                case '|':
                    sb.Append('\\').Append('|');
                    break;

                case '\n':
                case '\r':
                    sb.Append(' ');
                    break;

                default:
                    sb.Append(c);
                    break;
            }
        }

        return sb;
    }

    /// <summary>
    /// Appends provider distribution as "Provider1:Count1, Provider2:Count2" directly
    /// into the StringBuilder. Zero intermediate string allocations.
    /// No LINQ, no string.Join, no delegate allocation.
    /// </summary>
    public static StringBuilder AppendProviderDistribution(
        this StringBuilder sb,
        IReadOnlyDictionary<StorageProviderType, int> distribution)
    {
        if (distribution.Count == 0)
            return sb;

        var first = true;

        foreach (var kvp in distribution)
        {
            if (!first)
            {
                sb.Append(", ");
            }

            sb.Append(kvp.Key).Append(':').Append(kvp.Value);
            first = false;
        }

        return sb;
    }
}