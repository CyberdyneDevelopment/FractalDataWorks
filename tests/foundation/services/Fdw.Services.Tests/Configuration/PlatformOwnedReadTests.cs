using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using TestDualConfig = Fdw.Services.Tests.Configuration.DefaultConfigurationProviderTests.TestDualConfig;

namespace Fdw.Services.Tests.Configuration;

/// <summary>
/// FDW-9322: the platform's own member of a name is the one whose row a platform tenant owns. A read in the system context sees every tenant's rows, so a tenant that states a
/// member of the same name must neither be read nor make the name ambiguous; a name no platform tenant owns is not there, whatever the tenants state.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class PlatformOwnedReadTests
{
    private const string Named = "PipelineClient";
    private static readonly Guid PlatformRow = Guid.Parse("93220000-0000-0000-0000-000000000001");
    private static readonly Guid SecondPlatformRow = Guid.Parse("93220000-0000-0000-0000-000000000002");
    private static readonly Guid TenantARow = Guid.Parse("93220000-0000-0000-0000-000000000003");
    private static readonly Guid TenantBRow = Guid.Parse("93220000-0000-0000-0000-000000000004");
    private static readonly Guid TenantA = Guid.Parse("93220000-0000-0000-0000-00000000000a");
    private static readonly Guid TenantB = Guid.Parse("93220000-0000-0000-0000-00000000000b");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATenantsRowOfTheNameIsNotReadAndDoesNotMakeTheNameAmbiguous()
    {
        var provider = Provider((TenantARow, TenantA), (PlatformRow, PlatformTenants.DefaultTenant), (TenantBRow, TenantB));

        var read = await provider.PlatformOwnedId(Named, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBe(PlatformRow);
    }

    [Theory]
    [InlineData("global")]
    [InlineData("default")]
    [InlineData("system")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARowOfEachPlatformTenantIsThePlatformsOwn(string owner)
    {
        var tenant = owner switch
        {
            "global" => PlatformTenants.GlobalTenant,
            "default" => PlatformTenants.DefaultTenant,
            _ => PlatformTenants.SystemTenant,
        };
        var provider = Provider((TenantARow, TenantA), (PlatformRow, tenant));

        var read = await provider.PlatformOwnedId(Named, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBe(PlatformRow);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TwoTenantsEachStatingTheNameInTheirOwnTenantAreNeverReadAndNeverMakeItAmbiguousForTheHost()
    {
        // The platform declared the client; tenant A's admin and then tenant B's admin each create a connection of the same name in their own tenant. The host's read selects the
        // platform's row, and neither tenant's row is read or counted: the answer is a success, so it is not ConfigurationNameAmbiguous for anyone.
        var provider = Provider((PlatformRow, PlatformTenants.DefaultTenant), (TenantARow, TenantA), (TenantBRow, TenantB));

        var read = await provider.PlatformOwnedId(Named, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBe(PlatformRow);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ANameOnlyTenantsStateIsNotThereAndNoTenantsRowStandsInForIt()
    {
        var provider = Provider((TenantARow, TenantA), (TenantBRow, TenantB));

        var read = await provider.GetPlatformOwned(Named, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ANameNobodyStatesIsNotThere()
    {
        var read = await Provider().GetPlatformOwned(Named, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TwoPlatformTenantsStatingTheNameAreRefusedAsAmbiguous()
    {
        var provider = Provider((PlatformRow, PlatformTenants.GlobalTenant), (SecondPlatformRow, PlatformTenants.DefaultTenant), (TenantARow, TenantA));

        var read = await provider.GetPlatformOwned(Named, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Code.ShouldNotBeNull().Name.ShouldBe("ConfigurationNameAmbiguous");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-an-identifier")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARowThatStatesNoUsableTenantIsRefusedAndNeverTakenForThePlatformsOrATenants(string? tenant)
    {
        var provider = Provider((PlatformRow, tenant));

        var read = await provider.GetPlatformOwned(Named, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
    }

    // A real domain provider over a faked store. The rows that carry the name answer the read by name, each with the tenant its column states (an identifier, none, or
    // text that is not one); a read by id answers the domain row of that id.
    private static StoredChangeRefusalTests.DualProvider Provider(params (Guid Id, object? Tenant)[] rows)
    {
        var domainRows = rows.Select(row => new DomainConfiguration { Id = row.Id, Name = Named, Domain = "TestDual", Implementation = "Default" }).ToList();
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([StoredChangeRefusalTests.Store(true, "TestDualConfig")]);
        gateway.Setup(g => g.Execute<IEnumerable<DomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken __) => GenericResult<IEnumerable<DomainConfiguration>>.Success(
                ConditionsOf(command).FirstOrDefault(condition => condition.PropertyName == "Id")?.Value is Guid id
                    ? domainRows.Where(row => row.Id == id).ToList()
                    : domainRows));
        gateway.Setup(g => g.Execute<IEnumerable<TestDualConfig>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IEnumerable<TestDualConfig>>.Success([new TestDualConfig { Description = "as stored" }]));
        gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken __) => GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(
                ConditionsOf(command).Any(condition => condition.PropertyName == "Name")
                    ? rows.Select(row => StoredChangeRefusalTests.Row(("Id", row.Id), ("Name", Named), ("TenantId", row.Tenant), ("RowId", 7))).ToList()
                    : [StoredChangeRefusalTests.Row(("RowId", 7))]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(1000);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        var provider = new StoredChangeRefusalTests.DualProvider(gateways.Object);
        provider.Register("Default", new StoredChangeRefusalTests.DualImplementationProvider(gateways.Object));
        return provider;
    }

    private static IEnumerable<IFilterCondition> ConditionsOf(IDataCommand command)
        => command is IQueryCommand { Filter.Root: { } root } ? Conditions(root) : [];

    private static IEnumerable<IFilterCondition> Conditions(IFilterNode node)
    {
        switch (node)
        {
            case IFilterCondition condition:
                yield return condition;
                break;
            case FilterGroup group:
                foreach (var child in group.Nodes)
                    foreach (var condition in Conditions(child))
                        yield return condition;
                break;
            default:
                break;
        }
    }
}
