using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Messaging.Tests;

/// <summary>FDW-10819: the store the messages are kept in is one the platform keeps its own rows in.</summary>
[Trait("Category", "Security")]
public sealed class MessagingOperationalStoresTests
{
    private const string Configuration = "PlatformConfiguration";
    private static readonly Guid Tenant = Guid.Parse("12345678-1234-1234-1234-123456789012");

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePlatformsRowCountsAndATenantsDoesNot()
        => (await Names([Row("OpsDb", PlatformTenants.DefaultTenant), Row("NflDb", Tenant)])).Value.ShouldBe(["OpsDb"]);

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATenantsRowCountsWhereThePlatformHasNone()
        => (await Names([Row("OpsDb", Tenant), Row("opsdb", Tenant)])).Value.ShouldBe(["OpsDb"]);

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ASchemaWithoutTheTableKeepsNoMessages()
        => (await Names([Row("OpsDb", PlatformTenants.DefaultTenant)], container: "Other")).Value.ShouldBeEmpty();

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadThatFailsIsAFailure()
        => (await Names(null)).IsFailure.ShouldBeTrue();

    private static MessagingStoreConfiguration Row(string store, Guid tenant) => new() { DataStoreName = store, TenantId = tenant };

    private static Task<IGenericResult<IReadOnlyList<string>>> Names(IReadOnlyList<MessagingStoreConfiguration>? rows, string container = "MessagingConfiguration")
    {
        var declared = new Mock<IDataContainer>();
        declared.SetupGet(c => c.Name).Returns(container);
        var path = new Mock<IDataNodePath>();
        path.SetupGet(p => p.Name).Returns("msg");
        path.SetupGet(p => p.Containers).Returns([declared.Object]);
        var store = new Mock<IDataStore>();
        store.SetupGet(s => s.Name).Returns(Configuration);
        store.SetupGet(s => s.Paths).Returns([path.Object]);
        var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
        gateway.SetupGet(g => g.DataStores).Returns([store.Object]);
        gateway
            .Setup(g => g.Execute<IEnumerable<MessagingStoreConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(rows is null
                ? GenericResult<IEnumerable<MessagingStoreConfiguration>>.Failure(new GenericMessage("store down"))
                : GenericResult<IEnumerable<MessagingStoreConfiguration>>.Success(rows));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(provider => provider.Get(Configuration)).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        return new MessagingOperationalStores(gateways.Object, Configuration).Names(TestContext.Current.CancellationToken);
    }
}
