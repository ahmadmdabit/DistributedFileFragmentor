using System.Text.Json;
using System.Text.Json.Serialization;

using DistributedFileFragmentor.Application.Abstractions.Reporting;
using DistributedFileFragmentor.Application.Features.StorageExploration;
using DistributedFileFragmentor.Domain.Enums;

namespace DistributedFileFragmentor.Infrastructure.Reporting;

/// <summary>
/// <para>Generates storage reports in JSON format.</para>
/// <para>
/// Performance:
/// - Uses source-generated JsonSerializerContext (AOT-friendly, zero reflection)
/// - Direct Serialize → string (no MemoryStream/StreamReader round-trip)
/// - Single allocation: the final JSON string
/// - Synchronous serialization (in-memory, no I/O)
/// </para>
/// </summary>
public sealed class JsonStorageReporter : IStorageReporter
{
    private const string JsonMediaType = "application/json";

    /// <inheritdoc/>
    public StorageReportFormat Format => StorageReportFormat.Json;

    /// <inheritdoc/>
    /// <remarks>
    /// Fix #6: Method is synchronous but uses Async suffix for interface consistency.
    /// ValueTask allows synchronous completion without async state machine overhead.
    /// This is acceptable per ValueTask design guidelines for hot-path optimization.
    /// </remarks>
    public ValueTask<IReadOnlyList<ReportArtifact>> GenerateAsync(
        StorageExplorationResult result,
        string baseName,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);

        cancellationToken.ThrowIfCancellationRequested();

        // Direct serialize to string — single allocation
        // No MemoryStream, no StreamReader, no UTF-8 → UTF-16 decode pass
        var json = JsonSerializer.Serialize(
            result,
            StorageReportJsonContext.Default.StorageExplorationResult);

        var artifact = new ReportArtifact("", json, JsonMediaType);

        // ValueTask from synchronous result — zero async state machine overhead
        return new ValueTask<IReadOnlyList<ReportArtifact>>([artifact]);
    }
}

/// <summary>
/// <para>Source-generated JSON serialization context for storage reports.</para>
/// <para>
/// Advantages over runtime reflection-based JsonSerializerOptions:
/// - Zero reflection at runtime (all metadata computed at compile time)
/// - AOT/NativeAOT compatible (no dynamic code generation)
/// - Faster first-call (no warm-up cost for metadata caching)
/// - Smaller memory footprint (no cached reflection metadata)
/// - Trim-safe (linker can remove unused type metadata)
/// </para>
/// </summary>
[JsonSourceGenerationOptions(
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(StorageExplorationResult))]
internal sealed partial class StorageReportJsonContext : JsonSerializerContext;