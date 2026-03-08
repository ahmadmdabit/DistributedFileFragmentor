namespace DistributedFileFragmentor.Infrastructure.Services;

using DistributedFileFragmentor.Application.Abstractions.Maintenance;
using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Infrastructure.Configuration;
using DistributedFileFragmentor.Infrastructure.Data;
using DistributedFileFragmentor.Infrastructure.Storage.Providers;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ZLogger;

/// <summary>
/// Factory for creating storage providers on-demand with error handling.
/// Enables lazy initialization and fault isolation between providers.
/// </summary>
internal sealed class StorageProviderFactory : IStorageProviderFactory
{
    private readonly IOptions<FileSystemStorageOptions> _fileSystemOptions;
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<StorageProviderFactory> _logger;

    public StorageProviderFactory(
        IOptions<FileSystemStorageOptions> fileSystemOptions,
        IDbContextFactory<AppDbContext> dbContextFactory,
        ILoggerFactory loggerFactory,
        ILogger<StorageProviderFactory> logger)
    {
        _fileSystemOptions = fileSystemOptions;
        _dbContextFactory = dbContextFactory;
        _loggerFactory = loggerFactory;
        _logger = logger;
    }

    public IStorageProvider? TryCreateProvider(StorageProviderType providerType)
    {
        try
        {
            return providerType switch
            {
                StorageProviderType.FileSystem =>
                    new FileSystemStorageProvider(
                        _fileSystemOptions,
                        _loggerFactory.CreateLogger<FileSystemStorageProvider>()),
                StorageProviderType.Database =>
                    new DatabaseStorageProvider(
                        _dbContextFactory,
                        _loggerFactory.CreateLogger<DatabaseStorageProvider>()),
                _ => null
            };
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"Failed to initialize {providerType} provider: {ex.Message}");
            return null;
        }
    }

    public async ValueTask<(bool IsValid, string? ErrorMessage)> ValidateProviderAsync(
        StorageProviderType providerType, 
        CancellationToken cancellationToken)
    {
        try
        {
            return providerType switch
            {
                StorageProviderType.FileSystem => await ValidateFileSystemProviderAsync(cancellationToken),
                StorageProviderType.Database => await ValidateDatabaseProviderAsync(cancellationToken),
                _ => (false, $"Unknown provider type: {providerType}")
            };
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"Validation failed for {providerType} provider: {ex.Message}");
            return (false, ex.Message);
        }
    }

    private async ValueTask<(bool IsValid, string? ErrorMessage)> ValidateFileSystemProviderAsync(
        CancellationToken cancellationToken)
    {
        var configPath = _fileSystemOptions.Value.BasePath;
        
        // Apply same resolution logic as FileSystemStorageProvider
        var basePath = string.IsNullOrWhiteSpace(configPath)
            ? Path.Combine(AppContext.BaseDirectory, "FileStorageChunks")
            : Path.IsPathRooted(configPath)
                ? configPath
                : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, configPath));
        
        // Check 1: Directory exists
        if (!Directory.Exists(basePath))
        {
            return (false, $"FileSystem base path not found: {basePath}");
        }
        
        // Check 2: Directory is readable
        try
        {
            Directory.EnumerateFiles(basePath, "*.dff", SearchOption.TopDirectoryOnly).Take(1).ToList();
        }
        catch (UnauthorizedAccessException ex)
        {
            return (false, $"FileSystem base path not readable: {basePath} - {ex.Message}");
        }
        
        // Check 3: Directory is writable (create temp file)
        var testFile = Path.Combine(basePath, $".cleanup-test-{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllTextAsync(testFile, "test", cancellationToken).ConfigureAwait(false);
            await Task.Run(() => File.Delete(testFile), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return (false, $"FileSystem base path not writable: {basePath} - {ex.Message}");
        }
        
        return (true, null);
    }

    private async ValueTask<(bool IsValid, string? ErrorMessage)> ValidateDatabaseProviderAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            await using var context = await _dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            
            // Check 1: Database connection
            if (!await context.Database.CanConnectAsync(cancellationToken).ConfigureAwait(false))
            {
                return (false, "Database connection failed");
            }
            
            // Check 2: ChunkMetadata table exists (simple query)
            await context.ChunkMetadata
                .AsNoTracking()
                .AnyAsync(cancellationToken)
                .ConfigureAwait(false);
            
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, $"Database validation failed: {ex.Message}");
        }
    }
}
