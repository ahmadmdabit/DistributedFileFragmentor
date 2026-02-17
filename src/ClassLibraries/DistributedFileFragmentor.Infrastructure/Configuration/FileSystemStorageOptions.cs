using System.ComponentModel.DataAnnotations;

namespace DistributedFileFragmentor.Infrastructure.Configuration;

/// <summary>
/// Configuration options for FileSystem storage provider.
/// Validated at application startup via <see cref="IValidateOptions{TOptions}"/>.
/// </summary>
public class FileSystemStorageOptions
{
    /// <summary>
    /// Configuration section name for binding from appsettings.json.
    /// </summary>
    public const string SectionName = "Storage:FileSystem";

    /// <summary>
    /// Base path for storing file chunks. If not provided, defaults to {AppContext.BaseDirectory}/FileStorageChunks.
    /// </summary>
    [Required(ErrorMessage = "BasePath is required for FileSystem storage.")]
    [MinLength(1, ErrorMessage = "BasePath cannot be empty.")]
    public string BasePath { get; set; } = string.Empty;
}