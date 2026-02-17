using System.ComponentModel.DataAnnotations;

namespace DistributedFileFragmentor.Infrastructure.Configuration;

/// <summary>
/// Configuration options for storage providers.
/// Validated at application startup via <see cref="IValidateOptions{TOptions}"/>.
/// </summary>
public class StorageOptions
{
    public const string SectionName = "Storage";

    [Required(ErrorMessage = "FileSystem storage configuration is required.")]
    public FileSystemStorageOptions FileSystem { get; set; } = new();
}