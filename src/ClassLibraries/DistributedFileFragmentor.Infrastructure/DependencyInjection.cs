using DistributedFileFragmentor.Application.Abstractions.Hashing;
using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Application.Chunking;
using DistributedFileFragmentor.Infrastructure.Configuration;
using DistributedFileFragmentor.Infrastructure.Data;
using DistributedFileFragmentor.Infrastructure.Hashing;
using DistributedFileFragmentor.Infrastructure.Services;
using DistributedFileFragmentor.Infrastructure.Storage.Providers;
using DistributedFileFragmentor.Infrastructure.Storage.Strategies;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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

        // Hashing
        services.AddSingleton<IStreamHasher, Sha256StreamHasher>();

        // Chunking
        services.AddSingleton<IChunkingCalculator, AdaptiveChunkingCalculator>();

        // Storage Strategy
        services.AddSingleton<IDistributionStrategy, RoundRobinDistributionStrategy>();

        // Storage Providers
        services.AddSingleton<FileSystemStorageProvider>();
        services.AddSingleton<DatabaseStorageProvider>();

        // Register as IStorageStateProvider - Refer to `IDistributionStrategy` it accepts `IReadOnlyList<IStorageProvider> providers` 
        services.AddSingleton<IStorageStateProvider>(provider => provider.GetRequiredService<FileSystemStorageProvider>());
        services.AddSingleton<IStorageStateProvider>(provider => provider.GetRequiredService<DatabaseStorageProvider>());

        // Register as IStorageProvider - Refer to `IDistributionStrategy` it accepts `IReadOnlyList<IStorageProvider> providers` 
        services.AddSingleton<IStorageProvider>(provider => provider.GetRequiredService<FileSystemStorageProvider>());
        services.AddSingleton<IStorageProvider>(provider => provider.GetRequiredService<DatabaseStorageProvider>());

        return services;
    }
}