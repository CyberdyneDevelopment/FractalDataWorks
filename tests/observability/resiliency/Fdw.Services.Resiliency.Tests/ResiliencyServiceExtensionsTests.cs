using System;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using Shouldly;
using Fdw.Services.Resiliency.Extensions;
using Fdw.Services.Resiliency.Factories;

namespace Fdw.Services.Resiliency.Tests;

/// <summary>
/// Unit tests for the registration of the Default resiliency service type.
/// </summary>
/// <remarks>
/// Each test registers a fresh <see cref="DefaultResiliencyServiceType"/> with <c>force: true</c>, as the other registration tests of the repository do for one option. Going through
/// <c>ResiliencyServiceTypes.Register</c> did not give the test its own result (FDW-9146): the collection hands each option its <c>Register</c> without <c>force</c>, and the option the
/// collection holds is one instance for the whole process that remembers it has run, so the first test to register it got the factory and every later one got a builder with none.
/// </remarks>
[Collection(nameof(ResiliencyTestCollection))]
public sealed class ResiliencyServiceExtensionsTests
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void RegisterRegistersFactoryAsSingleton()
    {
        // Arrange
        var builder = Host.CreateApplicationBuilder();
        var services = builder.Services;
        services.AddLogging();

        // Act
        var registered = new DefaultResiliencyServiceType().Register(builder, NullLoggerFactory.Instance, force: true);

        // Assert
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        var descriptor = services.Single(service => service.ServiceType == typeof(IResiliencyPipelineFactory));
        descriptor.Lifetime.ShouldBe(ServiceLifetime.Singleton);
        descriptor.ImplementationType.ShouldBe(typeof(ResiliencyPipelineFactory));

        var serviceProvider = services.BuildServiceProvider();
        var factory = serviceProvider.GetService<IResiliencyPipelineFactory>();

        factory.ShouldNotBeNull();
        factory.ShouldBeOfType<ResiliencyPipelineFactory>();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public void RegisterDoesNotOverrideExistingRegistration()
    {
        // Arrange
        var builder = Host.CreateApplicationBuilder();
        var services = builder.Services;
        services.AddLogging();

        var stub = NSubstitute.Substitute.For<IResiliencyPipelineFactory>();
        services.AddSingleton(stub);

        // Act
        var registered = new DefaultResiliencyServiceType().Register(builder, NullLoggerFactory.Instance, force: true);

        // Assert
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        services.Count(descriptor => descriptor.ServiceType == typeof(IResiliencyPipelineFactory)).ShouldBe(1);

        var serviceProvider = services.BuildServiceProvider();
        var factory = serviceProvider.GetService<IResiliencyPipelineFactory>();
        factory.ShouldBe(stub);
    }
}
