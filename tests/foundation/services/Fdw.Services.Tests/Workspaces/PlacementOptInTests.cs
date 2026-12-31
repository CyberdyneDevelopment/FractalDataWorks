using System;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Calculations;
using Fdw.Services.Configuration;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-3692: the providers whose members sit in a workspace declare it, under a kind the workspace domain knows; a host that registers no
/// placement gets a stand-in that refuses every create and says why, and one that registers a placement gets that placement.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class PlacementOptInTests
{
    private static IConfigurationPlacement Placing() => new Mock<IConfigurationPlacement>().Object;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public void TheDataStoreProviderPlacesItsMembersAsADataStore()
    {
        var provider = new DataStoreConfigurationProvider(
            NullLogger<DataStoreConfigurationProvider>.Instance, Mock.Of<IConfigurationGatewayProvider>(), "PlatformConfiguration", "data", "DataStore", Placing(), Mock.Of<Fdw.Services.Authentication.Abstractions.Security.IAuthenticationContextAccessor>(), Mock.Of<Fdw.Services.Multitenancy.Abstractions.ICrossTenantChangePolicy>(),
            new Mock<IDescriptionWriter>(MockBehavior.Strict).Object, new Mock<IDescriptionReader>(MockBehavior.Strict).Object,
            new Mock<IDescriptionQueries>(MockBehavior.Strict).Object, new System.Lazy<Fdw.Services.Abstractions.ICitedConfigurations>(() => Moq.Mock.Of<Fdw.Services.Abstractions.ICitedConfigurations>()), new System.Lazy<Fdw.Services.Connections.Abstractions.IConnectionPurposeGate>(() => Moq.Mock.Of<Fdw.Services.Connections.Abstractions.IConnectionPurposeGate>()));

        WorkspaceItemTypes.ByName(provider.PlacementKind).ShouldNotBeSameAs(WorkspaceItemTypes.NotFound);
        provider.PlacementKind.ShouldBe("DataStore");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public void TheCalculationProviderPlacesItsMembersAsACalculation()
    {
        var provider = new CalculationConfigurationProvider(
            NullLogger<CalculationConfigurationProvider>.Instance, Mock.Of<IConfigurationGatewayProvider>(), "PlatformConfiguration", "calc", "CalculationEntity", Placing(),
            new Mock<IDescriptionWriter>(MockBehavior.Strict).Object, new Mock<IDescriptionReader>(MockBehavior.Strict).Object, new Mock<Fdw.Services.Descriptions.IDescriptionQueries>(MockBehavior.Strict).Object);

        WorkspaceItemTypes.ByName(provider.PlacementKind).ShouldNotBeSameAs(WorkspaceItemTypes.NotFound);
        provider.PlacementKind.ShouldBe("Calculation");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AHostWithNoPlacementRefusesEveryCreateAndNamesWhatIsMissing()
    {
        var placement = ConfigurationPlacementSource.From(new ServiceCollection().BuildServiceProvider());

        placement.ShouldBeOfType<UnavailablePlacement>();
        var placed = await placement.Place(new PlacementRequest("DataSet", Guid.NewGuid(), "NflTeams"), null!, TestContext.Current.CancellationToken);

        placed.IsFailure.ShouldBeTrue();
        placed.Messages.Select(message => message.Code).ShouldContain("SERVICES-61095");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AHostWithNoPlacementHasNoLinkToTakeAwayAndLetsTheDeleteGoAhead()
    {
        var placement = ConfigurationPlacementSource.From(new ServiceCollection().BuildServiceProvider());

        var unplaced = await placement.Unplace(new PlacementRequest("DataSet", Guid.NewGuid(), "NflTeams"), null!, TestContext.Current.CancellationToken);

        // FDW-8470, DR-12806: a host that places nothing keeps no link, so its deletes go ahead as before.
        unplaced.IsSuccess.ShouldBeTrue(unplaced.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AHostWithNoPlacementHasNoOwnershipToEndAndLetsTheWriteGoAhead()
    {
        var placement = ConfigurationPlacementSource.From(new ServiceCollection().BuildServiceProvider());

        var disowned = await placement.Disown(new PlacementRequest("DataSet", Guid.NewGuid(), "NflTeams"), Guid.NewGuid(), null!, TestContext.Current.CancellationToken);

        disowned.IsSuccess.ShouldBeTrue(disowned.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public void AHostThatRegisteredAPlacementGetsThatPlacement()
    {
        var registered = Placing();
        var services = new ServiceCollection().AddSingleton(registered).BuildServiceProvider();

        ConfigurationPlacementSource.From(services).ShouldBeSameAs(registered);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public void TheConnectionProviderPlacesAConnectionOnlyWhereItIsStated()
    {
        var provider = new ConnectionConfigurationProvider(
            NullLogger<ConnectionConfigurationProvider>.Instance, Mock.Of<IConfigurationGatewayProvider>(), "PlatformConfiguration", "conn", "Connection",
            new Lazy<IConfigurationPlacement>(Placing), new Mock<IDescriptionWriter>(MockBehavior.Strict).Object,
            new Mock<IDescriptionQueries>(MockBehavior.Strict).Object, new UnavailableAppLinks(), new Lazy<IConnectionPurposeGate>(Mock.Of<IConnectionPurposeGate>));
        var connection = Mock.Of<IConnectionImplementationConfiguration>();

        WorkspaceItemTypes.ByName(provider.PlacementKind).ShouldNotBeSameAs(WorkspaceItemTypes.NotFound);
        provider.PlacementKind.ShouldBe("Connection");
        provider.Needs(connection).ShouldBeFalse();
        provider.TakesStatedPlace(connection).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AHostWithNoPlacementRefusesTheMembersOfAWorkspace()
    {
        var members = await ConfigurationPlacementSource.From(new ServiceCollection().BuildServiceProvider())
            .InWorkspace(["DataSet"], "Team", TestContext.Current.CancellationToken);

        members.IsFailure.ShouldBeTrue();
        members.Messages.Select(message => message.Code).ShouldContain("SERVICES-91731");
    }
}
