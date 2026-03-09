using Microsoft.Extensions.DependencyInjection;
using DistributedFileFragmentor.Application;
using Mediator;
using FluentAssertions;
using NUnit.Framework;

namespace DistributedFileFragmentor.Application.Tests;

[TestFixture]
public class DependencyInjectionTests
{
    [Test]
    public void AddApplicationServices_Should_RegisterMediator_With_ScopedLifetime()
    {
        // Arrange (Covers lines 9, 11-14, 16-17)
        var services = new ServiceCollection();

        // Act
        services.AddApplicationServices();
        var serviceProvider = services.BuildServiceProvider();

        // Assert
        // 1. Check if IMediator is registered
        var mediator = serviceProvider.GetService<IMediator>();
        mediator.Should().NotBeNull();

        // 2. Verify Lifetime is Scoped (as configured in line 13)
        var descriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IMediator));
        descriptor.Should().NotBeNull();
        descriptor!.Lifetime.Should().Be(ServiceLifetime.Scoped);
    }
}