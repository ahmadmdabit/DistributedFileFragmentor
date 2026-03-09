using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using DistributedFileFragmentor.Infrastructure;
using DistributedFileFragmentor.Application.Abstractions.Data;
using DistributedFileFragmentor.Application.Abstractions.Storage;
using DistributedFileFragmentor.Infrastructure.Storage.Decorators;
using DistributedFileFragmentor.Infrastructure.Storage.Providers;
using FluentAssertions;
using NSubstitute;
using NUnit.Framework;

namespace DistributedFileFragmentor.Infrastructure.Tests;

[TestFixture]
public class DependencyInjectionTests
{
    [Test]
    public void AddInfrastructureServices_Should_Register_All_Services_And_Decorators()
    {
        // Arrange
        var services = new ServiceCollection();

        // Use a real Configuration object instead of a Substitute to avoid extension method issues
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Server=(localdb)\\mssqllocaldb;Database=TestDb;Trusted_Connection=True;",
                ["Storage:FileSystem:BasePath"] = "TestStorage"
            })
            .Build();

        services.AddLogging();

        // Act
        services.AddInfrastructureServices(configuration);
        var serviceProvider = services.BuildServiceProvider();

        // Assert - Verify IAppDbContext is registered and scoped (Covers lines 29-30)
        var appDbContext = serviceProvider.GetService<IAppDbContext>();
        appDbContext.Should().NotBeNull();

        // Verify it's scoped by requesting it twice in different scopes
        using (var scope1 = serviceProvider.CreateScope())
        using (var scope2 = serviceProvider.CreateScope())
        {
            var db1 = scope1.ServiceProvider.GetRequiredService<IAppDbContext>();
            var db2 = scope1.ServiceProvider.GetRequiredService<IAppDbContext>();
            var db3 = scope2.ServiceProvider.GetRequiredService<IAppDbContext>();

            db1.Should().BeSameAs(db2); // Same scope, same instance
            db1.Should().NotBeSameAs(db3); // Different scopes, different instances
        }

        // Assert - Verify other registrations (existing assertions)
        var providers = serviceProvider.GetServices<IStorageProvider>().ToList();
        providers.Should().HaveCount(2);
        providers.Should().Contain(p => p is ResilientStorageProvider);
        providers.Should().Contain(p => p is DatabaseStorageProvider);
    }

    [Test]
    public void AddInfrastructureServices_Should_ThrowException_When_ConnectionStringMissing()
    {
        // Arrange - Covers lines 29-30 (exception path)
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:FileSystem:BasePath"] = "TestStorage"
                // No ConnectionStrings:DefaultConnection
            })
            .Build();

        services.AddLogging();

        // Act
        Action act = () => services.AddInfrastructureServices(configuration);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Connection string 'DefaultConnection' not found in configuration.");
    }
}