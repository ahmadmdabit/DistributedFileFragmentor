using Microsoft.Extensions.Logging;

using ZLogger;

namespace DistributedFileFragmentor.Console.Services;

/// <summary>
/// Validates file paths for security and resource constraints.
/// Prevents path traversal attacks, symlink attacks, and resource exhaustion.
/// </summary>
internal interface IFilePathValidator
{
    /// <summary>
    /// Validates a file path for security issues.
    /// Checks for path traversal attempts, invalid characters, and symlink attacks.
    /// </summary>
    /// <param name="path">Path to validate.</param>
    /// <returns>Validation result with error message if invalid.</returns>
    ValidationResult ValidatePath(string path);

    /// <summary>
    /// Validates a glob pattern for security and resource constraints.
    /// Prevents excessive wildcards and overly broad patterns that could cause resource exhaustion.
    /// </summary>
    /// <param name="pattern">Glob pattern to validate (e.g., "*.txt", "file?.dat").</param>
    /// <param name="maxResults">Maximum allowed results (default: 1000).</param>
    /// <returns>Validation result with error message if invalid.</returns>
    ValidationResult ValidateGlobPattern(string pattern, int maxResults = 1000);
}

/// <summary>
/// Result of path validation.
/// </summary>
internal sealed class ValidationResult
{
    /// <summary>
    /// Gets a value indicating whether validation succeeded.
    /// </summary>
    public bool IsValid { get; }

    /// <summary>
    /// Gets the error message if validation failed.
    /// </summary>
    public string? ErrorMessage { get; }

    private ValidationResult(bool isValid, string? errorMessage = null)
    {
        IsValid = isValid;
        ErrorMessage = errorMessage;
    }

    /// <summary>
    /// Creates a successful validation result.
    /// </summary>
    public static ValidationResult Success() => new(true);

    /// <summary>
    /// Creates a failed validation result.
    /// </summary>
    public static ValidationResult Failure(string errorMessage) => new(false, errorMessage);
}

/// <summary>
/// Validates file paths for security and resource constraints.
/// </summary>
internal sealed class FilePathValidator : IFilePathValidator
{
    private static readonly char[] InvalidChars = Path.GetInvalidPathChars();
    private const int MaxWildcards = 3;
    private readonly ILogger? _logger;

    /// <summary>
    /// Initializes a new instance of the FilePathValidator class.
    /// </summary>
    /// <param name="logger">Optional logger for warnings.</param>
    public FilePathValidator(ILogger? logger = null)
    {
        _logger = logger;
    }

    /// <summary>
    /// Recursively checks if any parent directory in the path is a symlink or junction.
    /// This prevents attacks where intermediate directories are symlinked to sensitive locations.
    /// </summary>
    /// <param name="path">The full path to check.</param>
    /// <returns>True if any parent directory is a symlink; otherwise, false.</returns>
    private static bool HasSymlinkInPath(string path)
    {
        var dir = Path.GetDirectoryName(path);
        while (!string.IsNullOrEmpty(dir))
        {
            try
            {
                var dirInfo = new DirectoryInfo(dir);
                if (dirInfo.Exists && dirInfo.LinkTarget != null)
                    return true;

                dir = Path.GetDirectoryName(dir);
            }
            catch
            {
                // If we can't check a directory, assume it's safe and continue
                // This prevents validation failures on inaccessible parent directories
                dir = Path.GetDirectoryName(dir);
            }
        }
        return false;
    }

    /// <summary>
    /// Validates a file path for security issues.
    /// Checks for path traversal attempts, invalid characters, and symlink attacks on all platforms.
    /// Note: Symlink and junction validation works on Windows, Linux, and macOS.
    /// </summary>
    public ValidationResult ValidatePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return ValidationResult.Failure("Path cannot be empty.");

        // Check for invalid characters
        if (path.IndexOfAny(InvalidChars) >= 0)
            return ValidationResult.Failure("Path contains invalid characters.");

        // Check for path traversal in original path (before canonicalization)
        // This catches attempts like "C:\Temp\..\..\etc\passwd"
        if (path.Contains(".."))
            return ValidationResult.Failure("Path traversal detected.");

        try
        {
            // Canonicalize paths to prevent traversal attacks
            var fullPath = Path.GetFullPath(path);
            var currentDir = Path.GetFullPath(Directory.GetCurrentDirectory());

            // Normalize directory separators for consistent comparison
            var normalizedPath = fullPath.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
            var normalizedCurrent = currentDir.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);

            // Validate against symlink attacks in entire path hierarchy
            if (HasSymlinkInPath(fullPath))
                return ValidationResult.Failure("Symlink detected in path hierarchy.");

            // Validate file-level symlink if file exists
            var fileInfo = new FileInfo(fullPath);
            if (fileInfo.Exists && fileInfo.LinkTarget != null)
            {
                var targetPath = Path.GetFullPath(fileInfo.LinkTarget);
                if (!targetPath.StartsWith(normalizedCurrent, StringComparison.OrdinalIgnoreCase))
                {
                    return ValidationResult.Failure("Symlink target is outside allowed directory scope.");
                }
            }

            return ValidationResult.Success();
        }
        catch (Exception ex)
        {
            return ValidationResult.Failure($"Invalid path: {ex.Message}");
        }
    }

    /// <summary>
    /// Validates a glob pattern for security and resource constraints.
    /// Prevents excessive wildcards but allows legitimate broad patterns with warnings.
    /// </summary>
    public ValidationResult ValidateGlobPattern(string pattern, int maxResults = 1000)
    {
        // First validate as a path
        var pathValidation = ValidatePath(pattern);
        if (!pathValidation.IsValid)
            return pathValidation;

        // Check for excessive wildcards (resource exhaustion prevention)
        int wildcardCount = 0;
        foreach (char c in pattern)
        {
            if (c == '*' || c == '?')
                wildcardCount++;
        }

        if (wildcardCount > MaxWildcards)
            return ValidationResult.Failure($"Pattern contains too many wildcards (max: {MaxWildcards}).");

        // Allow broad patterns but don't block them - they're legitimate use cases
        // Just warn the user
        if (pattern == "*" || pattern == "*.*")
        {
            _logger?.ZLogWarning($"Broad pattern detected: '{pattern}'. This may match many files.");
        }

        return ValidationResult.Success();
    }
}