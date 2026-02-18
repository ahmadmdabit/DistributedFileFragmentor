using Microsoft.Extensions.Logging;
using ZLogger;

namespace DistributedFileFragmentor.Console.Services;

/// <summary>
/// Provides progress reporting to console with minimal allocations.
/// Thread-safe for concurrent progress reporting from multiple threads.
/// Logs completion events via structured logging.
/// </summary>
internal sealed class ConsoleProgressReporter : IProgress<int>
{
    private int lastPercentage = -1;
    private readonly int _totalItems;
    private readonly object _syncLock = new();
    private readonly ILogger? _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsoleProgressReporter"/> class.
    /// </summary>
    /// <param name="totalItems">The total number of items to process.</param>
    /// <param name="logger">Optional logger for completion events.</param>
    public ConsoleProgressReporter(int totalItems, ILogger? logger = null)
    {
        _totalItems = totalItems;
        _logger = logger;
    }

    /// <summary>
    /// Reports progress in a thread-safe manner.
    /// Minimizes allocations by only reporting on 10% increments.
    /// </summary>
    /// <param name="processedItems">Number of items processed so far.</param>
    public void Report(int processedItems)
    {
        if (_totalItems <= 0) return;

        int percentage = (processedItems * 100) / _totalItems;

        // Only report on 10% increments to reduce console I/O and allocations
        // Lock ensures thread-safe updates to lastPercentage and console writes
        lock (_syncLock)
        {
            if (percentage >= lastPercentage + 10 || percentage == 100)
            {
                lastPercentage = percentage;

                // Use composite formatting to minimize allocations
                System.Console.Write("\rProgress: ");
                System.Console.Write(percentage);
                System.Console.Write("% (");
                System.Console.Write(processedItems);
                System.Console.Write("/");
                System.Console.Write(_totalItems);
                System.Console.Write(")");

                if (percentage == 100)
                {
                    System.Console.WriteLine(); // Clear the line
                    _logger?.ZLogInformation($"Progress completed: {processedItems}/{_totalItems} items processed");
                }
            }
        }
    }
}
