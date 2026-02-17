using System.ComponentModel.DataAnnotations;

using Microsoft.Extensions.Options;

namespace DistributedFileFragmentor.Infrastructure.Configuration;

/// <summary>
/// Validates <see cref="StorageOptions"/> at application startup.
/// Ensures all required configuration values are present and valid.
/// </summary>
public class StorageOptionsValidator : IValidateOptions<StorageOptions>
{
    public ValidateOptionsResult Validate(string? name, StorageOptions options)
    {
        if (options == null)
        {
            return ValidateOptionsResult.Fail("StorageOptions cannot be null.");
        }

        var context = new ValidationContext(options);
        var results = new List<ValidationResult>();

        if (!Validator.TryValidateObject(options, context, results, validateAllProperties: true))
        {
            var errors = string.Join("; ", results.Select(r => r.ErrorMessage));
            return ValidateOptionsResult.Fail(errors);
        }

        return ValidateOptionsResult.Success;
    }
}