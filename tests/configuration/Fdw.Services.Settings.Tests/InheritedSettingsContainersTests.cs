using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Settings.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Settings.Tests;

/// <summary>
/// FDW-8233: a host is refused at start when its platform store declares part of what the inherited settings read, the server, tenant and
/// organization settings together, and a host that declares none of the tenant and organization settings starts and keeps its server setting reads.
/// </summary>
public sealed class InheritedSettingsContainersTests
{
    private const string Store = "PlatformConfiguration";

    private static readonly SettingsLayer[] Layers =
    [
        new(Store, "ServerSetting", "ServerSettingConfiguration", false),
        new(Store, "TenantSetting", "TenantSettingConfiguration", true),
        new(Store, "OrganizationSetting", "OrganizationSettingConfiguration", true),
    ];

    // The shapes of the shipped hosts: reference-etl and reference-scheduler before FDW-8233 (server and tenant settings), reference-api (all six),
    // a store with only the server settings, the Aegis server's store (no settings at all), and a store with the organization settings alone.
    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW8233")]
    [InlineData("ServerSetting,ServerSettingConfiguration,TenantSetting,TenantSettingConfiguration", false, "OrganizationSetting, OrganizationSettingConfiguration")]
    [InlineData("ServerSetting,ServerSettingConfiguration,TenantSetting,TenantSettingConfiguration,OrganizationSetting,OrganizationSettingConfiguration", true, "")]
    [InlineData("ServerSetting,ServerSettingConfiguration", true, "")]
    [InlineData("AegisCommand,PreApprovedCommandConfiguration", true, "")]
    [InlineData("OrganizationSetting,OrganizationSettingConfiguration", false, "ServerSetting, ServerSettingConfiguration, TenantSetting, TenantSettingConfiguration")]
    public void AStoreThatDeclaresAnyTenantOrOrganizationSettingsDeclaresAllSix(string declared, bool starts, string missing)
    {
        var checkedStore = InheritedSettingsContainers.Check(Declaring(declared.Split(',')), Layers, NullLogger<InheritedSettingsContainersTests>.Instance);

        checkedStore.IsSuccess.ShouldBe(starts, checkedStore.CurrentMessage);
        if (!starts)
        {
            checkedStore.Messages[^1].Code.ShouldBe("SETTINGS-60386");
            checkedStore.CurrentMessage.ShouldNotBeNull().ShouldContain(missing);
        }
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW8233")]
    public void AStoreTheHostCannotReachIsAFailureNotAPass()
    {
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.Get(Store)).Returns(Failure.From(new GenericMessage("the store is not declared")));

        InheritedSettingsContainers.Check(gateways.Object, Layers, NullLogger<InheritedSettingsContainersTests>.Instance).IsFailure.ShouldBeTrue();
    }

    // A provider that answers success with no gateway would leave nothing checked; the check refuses it with its own code instead of passing.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW8233")]
    public void AStoreAnsweredWithNoGatewayIsAFailureNotAPass()
    {
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.Get(Store)).Returns(Result<IConfigurationGateway>.NoValue());

        var checkedStore = InheritedSettingsContainers.Check(gateways.Object, Layers, NullLogger<InheritedSettingsContainersTests>.Instance);

        checkedStore.IsFailure.ShouldBeTrue();
        checkedStore.Messages[^1].Code.ShouldBe("SETTINGS-60387");
    }

    // The release manager's case: a host that declares the server settings only starts, and reads what it reads from the server setting provider.
    // The unrecorded-container policy (FDW-7988) also reads the tenant settings when the platform states the value unlocked and the run has a
    // tenant; on such a host that read fails, and so does that run's start, until the value is locked or the tenant settings are declared.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW8233")]
    public async Task AHostThatDeclaresTheServerSettingsOnlyStartsAndItsServerSettingReadsAnswer()
    {
        InheritedSettingsContainers.Check(Declaring(["ServerSetting", "ServerSettingConfiguration"]), Layers, NullLogger<InheritedSettingsContainersTests>.Instance)
            .IsSuccess.ShouldBeTrue();

        var tenant = System.Guid.CreateVersion7();
        var cancel = TestContext.Current.CancellationToken;

        var statesNothing = await Policy(platform: null).Allows(tenant, cancel);
        statesNothing.HasSucceeded(out _).ShouldBeTrue(statesNothing.CurrentMessage);

        var locked = await Policy(Platform(UnrecordedContainerOption.Refused, locked: true)).Allows(tenant, cancel);
        locked.HasSucceeded(out var lockedValue).ShouldBeTrue(locked.CurrentMessage);
        lockedValue.ShouldBeFalse();

        var unlocked = await Policy(Platform(UnrecordedContainerOption.Refused, locked: false)).Allows(tenant, cancel);
        unlocked.IsFailure.ShouldBeTrue();
        unlocked.Messages.Select(message => message.Code).ShouldContain("UNRECORDEDUSE-72961");
    }

    private static IConfigurationGatewayProvider Declaring(IEnumerable<string> names)
    {
        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Containers).Returns([.. names.Select(name =>
        {
            var container = new Mock<IDataContainer>();
            container.Setup(c => c.Name).Returns(name);
            return container.Object;
        })]);
        var store = new Mock<IDataStore>();
        store.Setup(s => s.Name).Returns(Store);
        store.Setup(s => s.Paths).Returns([path.Object]);
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.DataStores).Returns([store.Object]);
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.Get(Store)).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return gateways.Object;
    }

    private static ServerSettingImplementationConfiguration Platform(string value, bool locked) => new()
    {
        Name = SettingDefinitions.UnrecordedContainersInRuns,
        DataType = "String",
        SettingValue = value,
        IsActive = true,
        IsLocked = locked,
    };

    // The server settings answer; the tenant settings cannot be read, as on a host whose store does not declare them.
    private static UnrecordedContainerPolicy Policy(ServerSettingImplementationConfiguration? platform)
    {
        var server = new Mock<IServerSettingConfigurationProvider>(MockBehavior.Strict);
        server.Setup(s => s.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(platform is null
                ? ServerSettingStore.Records()
                : ServerSettingStore.Records(new DomainConfiguration { Name = SettingDefinitions.UnrecordedContainersInRuns }));
        server.Setup(s => s.Get(SettingDefinitions.UnrecordedContainersInRuns, It.IsAny<CancellationToken>()))
            .ReturnsAsync((platform is null ? Result<IServerSettingImplementationConfiguration>.NoValue() : Result<IServerSettingImplementationConfiguration>.Succeeded(platform)));
        var tenants = new Mock<ITenantSettingConfigurationProvider>(MockBehavior.Strict);
        tenants.Setup(t => t.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("DataContainer 'TenantSetting' not found in path 'settings'")));
        return new UnrecordedContainerPolicy(server.Object, tenants.Object, NullLogger<UnrecordedContainerPolicy>.Instance);
    }
}
