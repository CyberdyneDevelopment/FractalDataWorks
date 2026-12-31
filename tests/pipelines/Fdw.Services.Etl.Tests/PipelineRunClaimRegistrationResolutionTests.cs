using System;
using System.Linq;
using Fdw.Operations.Execution;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Tests;

/// <summary>
/// FDW-9172 (hs876): a service the claims registration makes can be resolved before the holder of the claim settings has started. FastEndpoints builds a route's endpoint, and so its
/// services, while the host maps its routes, which is before any hosted service starts; a registration that read the holder's numbers when it was resolved stopped the ETL host there.
/// </summary>
[Collection(EtlOperationalConnectionCollection.Name)]
public sealed class PipelineRunClaimRegistrationResolutionTests
{
    private static ServiceCollection Registered()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IHostPipelineRuns>(new StatedPipelineRuns("OpsDb"));

        // The recovery that takes the claims the procedures find lapsed is registered by a TryAdd, so a stand-in added first is the one resolved: it needs a run store this test has no part in.
        services.AddSingleton(new Mock<IPipelineLapsedClaims>().Object);
        PipelineExecutionRegistration.RegisterPipelineExecutionQueue(services).IsSuccess.ShouldBeTrue();

        // What the host provides and the claims registration asks for: the gateways, the pipeline provider, the settings, the environment, the slot and the clock.
        services.AddLogging();
        var gateways = new Mock<IDataGatewayProvider>();
        gateways.Setup(provider => provider.ByName(It.IsAny<string>())).Returns(new Mock<IDataGateway>().Object);
        services.AddSingleton(gateways.Object);
        services.AddSingleton(new Mock<IPipelineConfigurationProvider>().Object);
        services.AddSingleton(new Mock<IEffectiveSettingsProvider>().Object);
        services.AddSingleton(new Mock<IHostEnvironment>().Object);
        services.AddSingleton(new Mock<ISlotRole>().Object);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new Mock<IExecutionTenantScopes>().Object);
        services.AddSingleton(new Mock<IAuthenticationContextAccessor>().Object);
        return services;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void EveryServiceThatClaimsIsResolvedBeforeTheHolderOfTheClaimSettingsHasStarted()
    {
        var services = Registered();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        var keyHolds = Should.NotThrow(() => scope.ServiceProvider.GetRequiredService<IPipelineKeyHolds>());
        var claims = Should.NotThrow(() => scope.ServiceProvider.GetRequiredService<IPipelineRunClaimService>());
        var claiming = Should.NotThrow(() => scope.ServiceProvider.GetRequiredService<PipelineRunClaiming>());

        keyHolds.ShouldBeOfType<PipelineKeyHoldService>();
        claims.ShouldBeOfType<PipelineRunClaimService>();
        scope.ServiceProvider.GetRequiredService<IPipelineRunClaimReader>().ShouldBeOfType<PipelineRunClaimService>();
        claiming.ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void NoRegistrationHandsOutTheClaimSettingsThemselvesSoNoneReadsTheHolderWhenItIsResolved()
    {
        var services = Registered();

        services.Any(descriptor => descriptor.ServiceType == typeof(PipelineRunClaimSettings)).ShouldBeFalse(
            "a registration of the numbers is a factory that reads the holder when it is resolved, which a route's endpoint does before the host has started");
        services.Where(descriptor => descriptor.ServiceType == typeof(PipelineRunClaimSettingsHolder)).ShouldHaveSingleItem();
    }
}
