using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Console.Services;

/// <summary>
/// Simple progress reporter for operations where total count is unknown.
/// Unlike ConsoleProgressReporter, this implementation logs progress via structured logging only.
/// Suitable for cleanup operations with lazy enumeration (filesystem, database queries).
/// </summary>
internal sealed class SimpleProgressReporter : IProgress<int>
{
    private readonly ILogger? _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SimpleProgressReporter"/> class.
    /// </summary>
    /// <param name="logger">Optional logger for progress events.</param>
    public SimpleProgressReporter(ILogger? logger = null)
    {
        _logger = logger;
    }

    /// <summary>
    /// Reports progress by displaying the current count.
    /// </summary>
    /// <param name="processedItems">Number of items processed so far.</param>
    public void Report(int processedItems)
    {
        // Simple log without percentage
        _logger?.ZLogInformation($"Progress: {processedItems} files processed");
    }
}
