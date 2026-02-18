using System;
using System.Buffers;
using System.Runtime.CompilerServices;

using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Console.Services;

/// <summary>
/// Resolves glob patterns to file paths.
/// Supports wildcard patterns with validation and error handling.
/// </summary>
internal interface IGlobPatternResolver
{
    /// <summary>
    /// Asynchronously resolves glob patterns to file paths.
    /// Supports standard glob patterns: * (any characters), ? (single character).
    /// Examples: "*.txt", "file?.dat", "src/**/*.cs"
    /// </summary>
    /// <param name="patterns">Array of file paths or glob patterns.</param>
    /// <param name="ct">Cancellation token for operation cancellation.</param>
    /// <returns>Async enumerable of resolved file paths.</returns>
    IAsyncEnumerable<string> ResolveAsync(IEnumerable<string> patterns, CancellationToken ct);
}

/// <summary>
/// Resolves glob patterns to file paths with validation and error handling.
/// </summary>
internal sealed class GlobPatternResolver : IGlobPatternResolver
{
    private static readonly SearchValues<char> WildcardChars =
        SearchValues.Create(['*', '?']);

    private readonly IFilePathValidator _validator;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the GlobPatternResolver class.
    /// </summary>
    /// <param name="validator">Path validator for security checks.</param>
    /// <param name="logger">Logger for warnings and errors.</param>
    public GlobPatternResolver(IFilePathValidator validator, ILogger logger)
    {
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Asynchronously resolves glob patterns to file paths.
    /// </summary>
    public async IAsyncEnumerable<string> ResolveAsync(
        IEnumerable<string> patterns,
        [EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var pattern in patterns)
        {
            ct.ThrowIfCancellationRequested();

            // Validate pattern
            var validation = _validator.ValidateGlobPattern(pattern);
            if (!validation.IsValid)
            {
                _logger.ZLogWarning($"Invalid pattern: {validation.ErrorMessage}");
                continue;
            }

            // Check if pattern contains wildcards
            if (pattern.AsSpan().ContainsAny(WildcardChars))
            {
                await foreach (var file in ExpandWildcardPatternAsync(pattern, ct))
                {
                    yield return file;
                }
            }
            else
            {
                // Direct file path
                if (File.Exists(pattern))
                {
                    yield return pattern;
                }
                else
                {
                    _logger.ZLogWarning($"File not found: {pattern}");
                }
            }
        }
    }

    /// <summary>
    /// Asynchronously expands a wildcard pattern to matching file paths.
    /// </summary>
    private async IAsyncEnumerable<string> ExpandWildcardPatternAsync(
        string pattern,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var directory = Path.GetDirectoryName(pattern);
        if (string.IsNullOrEmpty(directory))
        {
            directory = Directory.GetCurrentDirectory();
        }

        var fileName = Path.GetFileName(pattern);

        await foreach (var file in EnumerateFilesAsync(directory, fileName, ct))
        {
            yield return file;
        }
    }

    /// <summary>
    /// Asynchronously enumerates files in a directory with cancellation support.
    /// Handles UnauthorizedAccessException gracefully by skipping inaccessible directories.
    /// </summary>
    private async IAsyncEnumerable<string> EnumerateFilesAsync(
        string directory,
        string pattern,
        [EnumeratorCancellation] CancellationToken ct)
    {
        IEnumerator<string> enumerator;
        try
        {
            enumerator = Directory.EnumerateFiles(directory, pattern).GetEnumerator();
        }
        catch (UnauthorizedAccessException)
        {
            _logger.ZLogWarning($"Access denied to directory: {directory}");
            yield break;
        }
        catch (DirectoryNotFoundException)
        {
            _logger.ZLogWarning($"Directory not found: {directory}");
            yield break;
        }

        try
        {
            bool hasItems = enumerator.MoveNext();
            if (hasItems)
            {
                await Task.Yield();

                do
                {
                    var item = string.Empty;
                    try
                    {
                        ct.ThrowIfCancellationRequested();
                        item = enumerator.Current;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // Skip inaccessible files during iteration
                        continue;
                    }
                    yield return item;
                } while (enumerator.MoveNext());
            }
        }
        finally
        {
            enumerator.Dispose();
        }
    }
}
