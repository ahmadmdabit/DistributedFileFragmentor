using System.Collections.Frozen;

using DistributedFileFragmentor.Application.Abstractions.Services;
using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Application.Services;

using Microsoft.Extensions.DependencyInjection;

namespace DistributedFileFragmentor.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddMediator(options => options.ServiceLifetime = ServiceLifetime.Scoped);

        // Register FrozenDictionary singleton to avoid repeated construction per scope
        services.AddSingleton(provider =>
            provider.GetRequiredService<IReadOnlyList<IStorageProvider>>()
                .ToFrozenDictionary(p => p.ProviderType));

        // Register business logic services
        services.AddScoped<IFileFragmentationService, FileFragmentationService>();
        services.AddScoped<IFileDeletionService, FileDeletionService>();
        services.AddScoped<IFileReassemblyService, FileReassemblyService>();

        return services;
    }
}