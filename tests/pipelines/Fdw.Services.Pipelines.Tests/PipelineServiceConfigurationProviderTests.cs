using Fdw.Configuration;
using System;
using System.Linq;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Commands;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;
using Fdw.Services.Data;
using Fdw.ServiceTypes;
using Fdw.Services.Hosts;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// Covers the registration of <see cref="PipelineServiceConfigurationProvider"/>, which the Pipeline domain
/// (<see cref="PipelineTypes"/>, FDW-6244) registers: one singleton is published under the domain interfaces
/// and the concrete alias; and <see cref="PipelineServiceTypes"/> registers no second provider and succeeds when
/// no operational connection is named.
/// The pipeline options, Echo among them, are singletons whose once-guard and registration count are process-wide, and this class registers them, so it runs in
/// the PipelineTypes.Registration collection with the other classes that do and never beside them (FDW-7541): a registration landing between another class's
/// read and assert broke TheOptionsRegistrationRunsOnceHoweverOftenTheDomainRegisters in r302. It also sets <c>PipelineServiceTypes.OperationalConnection</c>, a value
/// the whole process reads, so the classes that set it share the collection too (FDW-8934).
/// </summary>
[Trait("Category", "Configuration")]
[Collection("PipelineTypes.Registration")]
public sealed class PipelineServiceConfigurationProviderTests
{
    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Configuration")]
    public void RegisterPublishesOneSingletonUnderTheDomainInterfaceAndEveryForward()
    {
        // Arrange
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddLogging();
        builder.Services.AddSingleton<IConfigurationGatewayProvider>(new ConfigurationGatewayProvider());
        builder.Services.AddSingleton<IHostPipelineRuns>(new HostPipelineRuns("FdwReferenceApi", "OpsDb", carriesOutRuns: false, takesQueuedRuns: false));
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.IDescriptionWriter>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.Abstractions.IDescriptionReader>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.IDescriptionQueries>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton<Fdw.Services.Authentication.Abstractions.Security.IAuthenticationContextAccessor>(new Fdw.Services.Authentication.Abstractions.Security.AuthenticationContextAccessor());

        // Act
        PipelineTypes.Register(builder, NullLoggerFactory.Instance, force: true);

        // Assert
        using var provider = builder.Services.BuildServiceProvider();
        var byInterface = provider.GetRequiredService<IPipelineConfigurationProvider>();
        var concrete = provider.GetRequiredService<PipelineServiceConfigurationProvider>();
        concrete.ShouldBeSameAs(byInterface);
        // A domain provider since the domain/implementation split: it is published under the domain
        // contract, not the implementation-provider names it carried before.
        var asDomain = provider.GetRequiredService<IDomainConfigurationProvider<IPipelineImplementationConfiguration>>();

        asDomain.ShouldBeSameAs(concrete);
        concrete.DataStoreName.ShouldBe(PipelineTypes.ConfigurationConnection);
        concrete.PathName.ShouldBe("pipe");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public void ThePipelineProviderPlacesItsNewMembersThroughThePlacementTheHostRegistered()
    {
        // FDW-3692: pipelines are created through the ETL host, so the provider must take the placement from the host's own container,
        // whichever host that is, or every pipeline create there is refused.
        var registered = new Moq.Mock<IConfigurationPlacement>().Object;
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddLogging();
        builder.Services.AddSingleton<IConfigurationGatewayProvider>(new ConfigurationGatewayProvider());
        builder.Services.AddSingleton<IHostPipelineRuns>(new HostPipelineRuns("FdwReferenceApi", "OpsDb", carriesOutRuns: false, takesQueuedRuns: false));
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.IDescriptionWriter>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.Abstractions.IDescriptionReader>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.IDescriptionQueries>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton<Fdw.Services.Authentication.Abstractions.Security.IAuthenticationContextAccessor>(new Fdw.Services.Authentication.Abstractions.Security.AuthenticationContextAccessor());
        builder.Services.AddSingleton(registered);

        PipelineTypes.Register(builder, NullLoggerFactory.Instance, force: true);

        using var provider = builder.Services.BuildServiceProvider();
        var concrete = provider.GetRequiredService<IPipelineConfigurationProvider>().ShouldBeOfType<PipelineServiceConfigurationProvider>();
        concrete.Placement.ShouldBeSameAs(registered);
        concrete.PlacementKind.ShouldBe("Pipeline");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public void ThePipelineProviderRefusesToPlaceWhenTheHostRegisteredNoPlacement()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddLogging();
        builder.Services.AddSingleton<IConfigurationGatewayProvider>(new ConfigurationGatewayProvider());
        builder.Services.AddSingleton<IHostPipelineRuns>(new HostPipelineRuns("FdwReferenceApi", "OpsDb", carriesOutRuns: false, takesQueuedRuns: false));
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.IDescriptionWriter>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.Abstractions.IDescriptionReader>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.IDescriptionQueries>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton<Fdw.Services.Authentication.Abstractions.Security.IAuthenticationContextAccessor>(new Fdw.Services.Authentication.Abstractions.Security.AuthenticationContextAccessor());

        PipelineTypes.Register(builder, NullLoggerFactory.Instance, force: true);

        using var provider = builder.Services.BuildServiceProvider();
        provider.GetRequiredService<IPipelineConfigurationProvider>().ShouldBeOfType<PipelineServiceConfigurationProvider>().Placement.ShouldBeOfType<UnavailablePlacement>();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void RegisterOffersNoSecondServiceProviderForThePipelineDomain()
    {
        // FDW-3608: the pipeline domain's one service provider is EtlPipelineProvider, which holds the
        // Graph factory. This collection registered a second one over the same rows that held no factory
        // and that nothing resolved; it is gone, and this collection registers configuration only.
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddLogging();
        builder.Services.AddSingleton<IConfigurationGatewayProvider>(new ConfigurationGatewayProvider());
        builder.Services.AddSingleton<IHostPipelineRuns>(new HostPipelineRuns("FdwReferenceApi", "OpsDb", carriesOutRuns: false, takesQueuedRuns: false));
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.IDescriptionWriter>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.Abstractions.IDescriptionReader>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.IDescriptionQueries>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton<Fdw.Services.Authentication.Abstractions.Security.IAuthenticationContextAccessor>(new Fdw.Services.Authentication.Abstractions.Security.AuthenticationContextAccessor());
        PipelineServiceTypes.Register(builder, NullLoggerFactory.Instance, force: true).IsSuccess.ShouldBeTrue();

        builder.Services.ShouldNotContain(d =>
            d.ServiceType.IsGenericType
            && d.ServiceType.GetGenericTypeDefinition() == typeof(IDomainServiceProvider<,>)
            && d.ServiceType.GetGenericArguments()[1] == typeof(IPipelineImplementationConfiguration));
    }

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Configuration")]
    public void RegisterSucceedsOnAHostWithNoPipelineRunsRow()
    {
        // Every host registers this domain as part of the platform bootstrap, including hosts that never
        // read its operational data and so have no PipelineRuns row. Refusing to register them took every
        // reference host down at boot once already; this is the regression guard for that, not a preference.
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddLogging();
        builder.Services.AddSingleton<IConfigurationGatewayProvider>(new ConfigurationGatewayProvider());
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.IDescriptionWriter>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.Abstractions.IDescriptionReader>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton(new Mock<Fdw.Services.Descriptions.IDescriptionQueries>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton<Fdw.Services.Authentication.Abstractions.Security.IAuthenticationContextAccessor>(new Fdw.Services.Authentication.Abstractions.Security.AuthenticationContextAccessor());
        builder.Services.AddSingleton<IHostPipelineRuns>(new HostPipelineRuns("FdwReference.Scheduler.Server", null, carriesOutRuns: false, takesQueuedRuns: false));

        var result = PipelineServiceTypes.Register(builder, NullLoggerFactory.Instance, force: true);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage?.ToString());
    }
}
