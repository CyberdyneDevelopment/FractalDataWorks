using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Connections.MsSql;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Connections.Tests;

/// <summary>FDW-10905: the global and the default tenant, whose connections every tenant reads, never have two connections of one name.</summary>
[Trait("Category", "DataIntegrity")]
public sealed class SharedConnectionNameTests
{
    private const string Store = "PlatformConfiguration";
    private const string Held = "Held";

    public static TheoryData<Guid, Guid> SharedTenants => new()
    {
        { PlatformTenants.GlobalTenant, PlatformTenants.DefaultTenant },
        { PlatformTenants.DefaultTenant, PlatformTenants.GlobalTenant },
    };

    [Theory]
    [MemberData(nameof(SharedTenants))]
    [Trait("Priority", "P0")]
    public async Task ACreateInOneSharedTenantIsRefusedForANameTheOtherHas(Guid holder, Guid writer)
    {
        var transaction = Holding("warehouse", holder);

        var made = await Provider(transaction, writer).Create(new MsSqlConnectionConfiguration(), "Connection", Held, "warehouse", TestContext.Current.CancellationToken);

        made.IsFailure.ShouldBeTrue();
        made.Messages[^1].Code.ShouldBe("SERVICES-40001");
        transaction.Verify(t => t.Commit(It.IsAny<CancellationToken>()), Times.Never);
    }

    // A table that holds one row of a tenant and answers a read as its filter states.
    private static Mock<IDataGatewayTransaction> Holding(string name, Guid tenant)
    {
        var transaction = new Mock<IDataGatewayTransaction>();
        transaction
            .Setup(t => t.Execute<IEnumerable<ConnectionDomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => GenericResult<IEnumerable<ConnectionDomainConfiguration>>.Success(
                command is IQueryCommand { Filter.Root: { } root } && Meets(root, name, tenant)
                    ? new List<ConnectionDomainConfiguration> { new() { Id = Guid.NewGuid(), Name = name, Domain = "Connection", Implementation = Held } }
                    : new List<ConnectionDomainConfiguration>()));
        transaction.Setup(t => t.Rollback(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        return transaction;
    }

    private static bool Meets(IFilterNode node, string name, Guid tenant)
    {
        if (node is FilterGroup group)
        {
            return group.Operator == LogicalOperator.Or
                ? group.Nodes.Any(child => Meets(child, name, tenant))
                : group.Nodes.All(child => Meets(child, name, tenant));
        }

        var condition = (IFilterCondition)node;
        return condition.PropertyName switch
        {
            "Name" => Equals(condition.Value, name),
            "TenantId" => condition.Value is IEnumerable many ? many.Cast<object?>().Contains(tenant) : Equals(condition.Value, tenant),
            _ => true,
        };
    }

    private static ConnectionConfigurationProvider Provider(Mock<IDataGatewayTransaction> transaction, Guid systemTenant)
    {
        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Container("Connection")).Returns(GenericResult<IDataContainer>.Success(Mock.Of<IDataContainer>()));
        var store = new Mock<IDataStore>();
        store.SetupGet(s => s.Name).Returns(Store);
        store.Setup(s => s.Path("conn")).Returns(GenericResult<IDataNodePath>.Success(path.Object));
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([store.Object]);
        gateway.SetupGet(g => g.SystemContextTenant).Returns(systemTenant);
        gateway.Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataGatewayTransaction>.Success(transaction.Object));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        var implementation = new Mock<IConfigurationWriteParticipant<IConnectionImplementationConfiguration>>();
        implementation.SetupGet(p => p.ConfigurationType).Returns(typeof(MsSqlConnectionConfiguration));

        var provider = new ConnectionConfigurationProvider(
            NullLogger<ConnectionConfigurationProvider>.Instance, gateways.Object, Store, "conn", "Connection",
            new Lazy<IConfigurationPlacement>(() => new UnavailablePlacement()), Mock.Of<IDescriptionWriter>(), Mock.Of<IDescriptionQueries>(), new UnavailableAppLinks(),
            new Lazy<IConnectionPurposeGate>(() => new PurposeGateDouble()));
        var registered = provider.Register(Held, implementation.Object);
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        return provider;
    }
}
