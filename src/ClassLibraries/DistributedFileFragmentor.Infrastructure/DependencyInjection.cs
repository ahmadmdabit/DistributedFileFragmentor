using System.Collections.Frozen;

using DistributedFileFragmentor.Application.Abstractions.Data;
using DistributedFileFragmentor.Application.Abstractions.Hashing;
using DistributedFileFragmentor.Application.Abstractions.Maintenance;
using DistributedFileFragmentor.Application.Abstractions.Reporting;
using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Application.Chunking;
using DistributedFileFragmentor.Domain.Enums;
using DistributedFileFragmentor.Infrastructure.Configuration;
using DistributedFileFragmentor.Infrastructure.Data;
using DistributedFileFragmentor.Infrastructure.Hashing;
using DistributedFileFragmentor.Infrastructure.Reporting;
using DistributedFileFragmentor.Infrastructure.Services;
using DistributedFileFragmentor.Infrastructure.Storage.Decorators;
using DistributedFileFragmentor.Infrastructure.Storage.Providers;
using DistributedFileFragmentor.Infrastructure.Storage.Strategies;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DistributedFileFragmentor.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Register configuration instance
        services.AddSingleton<IConfiguration>(configuration);

        // Configuration Validation: FileSystem Storage Options
        services.AddOptions<FileSystemStorageOptions>()
            .Bind(configuration.GetSection(FileSystemStorageOptions.SectionName))
            .ValidateOnStart();

        var connectionString = configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrEmpty(connectionString))
        {
            throw new InvalidOperationException("Connection string 'DefaultConnection' not found in configuration.");
        }

        // Database Context
        services.AddDbContextFactory<AppDbContext>(options =>
            options.UseSqlServer(connectionString,
                b => b.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)));

        // Register IAppDbContext for scoped access
        services.AddScoped<IAppDbContext>(provider =>
            provider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());

        // Hashing
        services.AddSingleton<IStreamHasher, Sha256StreamHasher>();

        // Chunking
        services.AddSingleton<IChunkingCalculator, AdaptiveChunkingCalculator>();

        // Storage Strategy
        services.AddSingleton<IDistributionStrategy, RoundRobinDistributionStrategy>();

        // Storage Providers
        services.AddSingleton<FileSystemStorageProvider>();
        services.AddSingleton<DatabaseStorageProvider>();

        // Register ResilientStorageProvider as a Singleton to share Circuit Breaker state
        services.AddSingleton<ResilientStorageProvider>(provider =>
        {
            var fileSystemProvider = provider.GetRequiredService<FileSystemStorageProvider>();
            var logger = provider.GetRequiredService<ILogger<ResilientStorageProvider>>();
            return new ResilientStorageProvider(fileSystemProvider, logger);
        });

        // Forward interfaces to the single ResilientStorageProvider instance
        services.AddSingleton<IStorageStateProvider>(provider => provider.GetRequiredService<ResilientStorageProvider>());
        services.AddSingleton<IStorageProvider>(provider => provider.GetRequiredService<ResilientStorageProvider>());

        // Register Database provider for both interfaces as well
        services.AddSingleton<IStorageStateProvider>(provider => provider.GetRequiredService<DatabaseStorageProvider>());
        services.AddSingleton<IStorageProvider>(provider => provider.GetRequiredService<DatabaseStorageProvider>());

        // Register collection of IStorageStateProvider for GetStorageStateHandler
        services.AddSingleton<IReadOnlyList<IStorageStateProvider>>(provider =>
        {
            var providers = new List<IStorageStateProvider>
            {
                provider.GetRequiredService<ResilientStorageProvider>(),
                provider.GetRequiredService<DatabaseStorageProvider>()
            };
            return providers.AsReadOnly();
        });

        // Register collection of IStorageProvider for FragmentFileHandler
        services.AddSingleton<IReadOnlyList<IStorageProvider>>(provider =>
        {
            var providers = new List<IStorageProvider>
            {
                provider.GetRequiredService<ResilientStorageProvider>(),
                provider.GetRequiredService<DatabaseStorageProvider>()
            };
            return providers.AsReadOnly();
        });

        // Register FrozenDictionary for FileFragmentationService
        // services.AddSingleton<FrozenDictionary<StorageProviderType, IStorageProvider>>(provider =>
        // {
        //     var resilientProvider = provider.GetRequiredService<ResilientStorageProvider>();
        //     var databaseProvider = provider.GetRequiredService<DatabaseStorageProvider>();

        //     var dictionary = new Dictionary<StorageProviderType, IStorageProvider>
        //     {
        //         [StorageProviderType.FileSystem] = resilientProvider,
        //         [StorageProviderType.Database] = databaseProvider
        //     };

        //     return dictionary.ToFrozenDictionary();
        // });

        // Storage Provider Factory for lazy initialization and fault isolation
        services.AddScoped<IStorageProviderFactory, StorageProviderFactory>();

        // Storage Reporters
        services.AddSingleton<IStorageReporter, CsvStorageReporter>();
        services.AddSingleton<IStorageReporter, JsonStorageReporter>();
        services.AddSingleton<IStorageReporter, MarkdownStorageReporter>();

        // Cleanup Service (Infrastructure layer handles storage-specific cleanup)
        services.AddScoped<ICleanupService, StorageCleanupService>();

        return services;
    }
}