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
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Connections.Tests;

/// <summary>FDW-10801: <see cref="ConnectionPurposeGate"/> reads what a connection is granted for across tenants, and refuses when it cannot.</summary>
[Trait("Category", "Security")]
public sealed class ConnectionPurposeGateTests
{
    private static readonly Guid ConnectionId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AConnectionWithNoGrantIsAdmitted()
        => (await new Fixture().Gate.Admit("NflDb", TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AGrantedConnectionIsRefusedWithTheCodeThePurposeAndNoTenant()
    {
        var fixture = new Fixture { Grants = [new ConnectionGrantPurposeConfiguration { ConnectionName = "Records", Purpose = "DocumentRecords" }] };

        var refused = await fixture.Gate.Admit("Records", TestContext.Current.CancellationToken);

        refused.IsFailure.ShouldBeTrue();
        refused.Code.ShouldNotBeNull().Name.ShouldBe("ConnectionServesPurpose");
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("DocumentRecords");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheGrantsAreReadAsTheSystemAndTheCallerIsPutBack()
    {
        var fixture = new Fixture();
        var caller = fixture.Accessor.Current;

        (await fixture.Gate.Admit("NflDb", TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        fixture.ReadAs.ShouldHaveSingleItem().ShouldNotBeNull().IsSystemContext.ShouldBeTrue();
        fixture.Accessor.Current.ShouldBeSameAs(caller);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadThatFailsRefusesTheConnection()
    {
        var fixture = new Fixture { Fails = true };

        (await fixture.Gate.Admit("NflDb", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await fixture.Gate.Admit(ConnectionId, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AConnectionTheHostListsForDocumentRecordsIsRefusedWithoutARead()
    {
        var fixture = new Fixture();
        fixture.Declared.Setup(declared => declared.ServesDocumentRecords("Records")).Returns(true);

        var refused = await fixture.Gate.Admit("Records", TestContext.Current.CancellationToken);

        refused.Code.ShouldNotBeNull().Name.ShouldBe("ConnectionServesPurpose");
        fixture.ReadAs.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AConnectionAskedForByIdIsJudgedByItsName()
    {
        var granted = new Fixture
        {
            Names = [new ConnectionNameConfiguration { Id = ConnectionId, Name = "Records" }],
            Grants = [new ConnectionGrantPurposeConfiguration { ConnectionName = "Records", Purpose = "DocumentRecords" }],
        };

        (await granted.Gate.Admit(ConnectionId, TestContext.Current.CancellationToken)).Code.ShouldNotBeNull().Name.ShouldBe("ConnectionServesPurpose");
        (await new Fixture().Gate.Admit(ConnectionId, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AGrantedConnectionKeepsItsNameAndTheGrantsAreReadAnew()
    {
        var granted = new Fixture { Grants = [new ConnectionGrantPurposeConfiguration { ConnectionName = "Records", Purpose = "DocumentRecords" }] };

        var refused = await granted.Gate.AdmitRename("Records", "Archive", TestContext.Current.CancellationToken);

        refused.Code.ShouldNotBeNull().Name.ShouldBe("ConnectionKeepsItsName");
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("'Archive'");
        granted.FromCache.ShouldBe([false]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AConnectionTheHostListsForDocumentRecordsKeepsItsName()
    {
        var fixture = new Fixture();
        fixture.Declared.Setup(declared => declared.ServesDocumentRecords("Records")).Returns(true);

        (await fixture.Gate.AdmitRename("Records", "Archive", TestContext.Current.CancellationToken)).Code.ShouldNotBeNull().Name.ShouldBe("ConnectionKeepsItsName");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AConnectionWithNoGrantTakesANewNameAndAReadThatFailsRefusesIt()
    {
        (await new Fixture().Gate.AdmitRename("NflDb", "Archive", TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await new Fixture { Fails = true }.Gate.AdmitRename("NflDb", "Archive", TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [Trait("Priority", "P0")]
    public void AHostThatDeclaresTheConnectionsAndNotTheirGrantsIsRefusedAtStart(bool connections, bool grants, bool starts)
    {
        var fixture = new Fixture { Declares = [.. new[] { (Is: connections, Name: "conn.Connection"), (Is: grants, Name: "tenant.ConnectionGrantConfiguration") }.Where(c => c.Is).Select(c => c.Name)] };

        var declared = fixture.Gate.Declared();

        declared.IsSuccess.ShouldBe(starts, declared.CurrentMessage);
        if (!starts)
        {
            declared.Messages.ShouldHaveSingleItem().Code.ShouldBe("CONNECTIONS-60393");
        }
    }

    // FDW-10819
    [Theory]
    [InlineData("the platform's store on it", true)]
    [InlineData("the platform's store on another", false)]
    [InlineData("a tenant's store of the name on it beside the platform's", false)]
    [InlineData("a tenant's store of the name on it alone", true)]
    [InlineData("no store of the name", false)]
    [Trait("Priority", "P0")]
    public async Task AConnectionHoldsThePlatformsRowsWhenAStoreOfThePlatformIsOnIt(string stores, bool holds)
    {
        var token = TestContext.Current.CancellationToken;
        var fixture = new Fixture
        {
            Names = [new ConnectionNameConfiguration { Id = ConnectionId, Name = "Operations" }],
            Operational = ["OpsDb"],
            Declares = ["data.DataStore"],
            Stores = stores switch
            {
                "the platform's store on it" => [Store(PlatformTenants.DefaultTenant, ConnectionId)],
                "the platform's store on another" => [Store(PlatformTenants.DefaultTenant, Guid.CreateVersion7())],
                "a tenant's store of the name on it beside the platform's" => [Store(PlatformTenants.GlobalTenant, Guid.CreateVersion7()), Store(Guid.CreateVersion7(), ConnectionId)],
                "a tenant's store of the name on it alone" => [Store(Guid.CreateVersion7(), ConnectionId)],
                _ => [],
            },
        };

        var answer = await fixture.Gate.HoldsPlatformRows(ConnectionId, token);
        var admitted = await fixture.Gate.AdmitOwnData(ConnectionId, null, token);

        answer.IsSuccess.ShouldBeTrue(answer.CurrentMessage);
        answer.Value.ShouldBe(holds);
        admitted.IsSuccess.ShouldBe(!holds, admitted.CurrentMessage);
        fixture.ReadAs.ShouldAllBe(reader => reader != null && reader.IsSystemContext);
        if (holds)
        {
            admitted.Code.ShouldNotBeNull().Name.ShouldBe("ConnectionHoldsPlatformRows");
            admitted.CurrentMessage.ShouldNotBeNull().ShouldContain("'Operations'");
        }
    }

    // FDW-10819
    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePlatformsOwnStoreIsSavedOnItsConnectionAndNoOther()
    {
        var token = TestContext.Current.CancellationToken;
        var own = Store(PlatformTenants.DefaultTenant, ConnectionId);
        var fixture = new Fixture { Operational = ["OpsDb"], Declares = ["data.DataStore"], Stores = [own] };

        (await fixture.Gate.AdmitOwnData(ConnectionId, own.Id, token)).IsSuccess.ShouldBeTrue();
        (await fixture.Gate.AdmitOwnData(ConnectionId, Guid.CreateVersion7(), token)).IsFailure.ShouldBeTrue();
    }

    // FDW-10819
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Priority", "P0")]
    public async Task AReadOfThePlatformsStoresThatFailsRefusesTheConnection(bool namesFail)
    {
        var token = TestContext.Current.CancellationToken;
        var fixture = new Fixture { Operational = namesFail ? null : ["OpsDb"], Declares = ["data.DataStore"], Fails = !namesFail };

        (await fixture.Gate.HoldsPlatformRows(ConnectionId, token)).IsFailure.ShouldBeTrue();
        (await fixture.Gate.AdmitOwnData(ConnectionId, null, token)).IsFailure.ShouldBeTrue();
    }

    // FDW-10829
    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePlatformsConnectionsAreTheHostsAndThoseOfItsStoredStores()
    {
        var fixture = new Fixture { Operational = ["OpsDb"], Declares = ["data.DataStore"], Stores = [Store(PlatformTenants.DefaultTenant, ConnectionId)] };
        var host = Mock.Of<IConnectionImplementationConfiguration>();
        var stored = Mock.Of<IConnectionImplementationConfiguration>();
        fixture.Host.SetupGet(h => h.Declared).Returns([host]);
        fixture.Stored.Setup(s => s.Get(ConnectionId, ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .Callback(() => fixture.ReadAs.Add(fixture.Accessor.Current))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(stored));

        var read = await fixture.Gate.PlatformConnections(TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBe([host, stored]);
        fixture.ReadAs.ShouldAllBe(reader => reader != null && reader.IsSystemContext);
    }

    // FDW-10829
    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePlatformsConnectionsFailWhenOneOfThemIsNotRead()
    {
        var fixture = new Fixture { Operational = ["OpsDb"], Declares = ["data.DataStore"], Stores = [Store(PlatformTenants.DefaultTenant, ConnectionId)] };
        fixture.Host.SetupGet(h => h.Declared).Returns([]);
        fixture.Stored.Setup(s => s.Get(ConnectionId, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Failure(new GenericMessage("store down")));

        (await fixture.Gate.PlatformConnections(TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    private static DataStoreConnectionConfiguration Store(Guid tenantId, Guid connectionId)
        => new() { Id = Guid.CreateVersion7(), Name = "OpsDb", TenantId = tenantId, ConnectionId = connectionId };

    private sealed class Fixture
    {
        public Fixture()
        {
            Accessor = new CallerHolder { Current = new Mock<IAuthenticationContext>().Object };
            var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
            Answers(gateway, () => Grants);
            Answers(gateway, () => Names);
            Answers(gateway, () => Stores);
            gateway.SetupGet(g => g.DataStores).Returns(() => [Declaration()]);
            var part = new Mock<IOperationalStores>();
            part.Setup(p => p.Names(It.IsAny<CancellationToken>())).ReturnsAsync(() =>
            {
                ReadAs.Add(Accessor.Current);
                return Operational is { } names
                    ? GenericResult<IReadOnlyList<string>>.Success(names)
                    : GenericResult<IReadOnlyList<string>>.Failure(new GenericMessage("the names are not read"));
            });
            var gateways = new Mock<IConfigurationGatewayProvider>();
            gateways.Setup(provider => provider.Get("PlatformConfiguration")).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
            Gate = new ConnectionPurposeGate(gateways.Object, "PlatformConfiguration", Declared.Object, Host.Object, new Lazy<IConnectionConfigurationProvider>(() => Stored.Object), [part.Object], Accessor, NullLogger<ConnectionPurposeGate>.Instance);
        }

        public ConnectionPurposeGate Gate { get; }

        public Mock<IDeclaredDocumentRecordConnectionProvider> Declared { get; } = new();

        public Mock<IDeclaredConnectionProvider> Host { get; } = new();

        public Mock<IConnectionConfigurationProvider> Stored { get; } = new(MockBehavior.Strict);

        public CallerHolder Accessor { get; }

        public List<IAuthenticationContext?> ReadAs { get; } = [];

        public List<bool> FromCache { get; } = [];

        public IReadOnlyList<ConnectionGrantPurposeConfiguration> Grants { get; init; } = [];

        public IReadOnlyList<ConnectionNameConfiguration> Names { get; init; } = [];

        public IReadOnlyList<DataStoreConnectionConfiguration> Stores { get; init; } = [];

        public IReadOnlyList<string>? Operational { get; init; } = [];

        public bool Fails { get; init; }

        public IReadOnlyList<string> Declares { get; init; } = [];

        private IDataStore Declaration()
        {
            var paths = Declares.Select(declared =>
            {
                var container = new Mock<IDataContainer>();
                container.SetupGet(c => c.Name).Returns(declared.Split('.')[1]);
                var path = new Mock<IDataNodePath>();
                path.SetupGet(p => p.Name).Returns(declared.Split('.')[0]);
                path.SetupGet(p => p.Containers).Returns([container.Object]);
                return path.Object;
            }).ToList();
            var store = new Mock<IDataStore>();
            store.SetupGet(s => s.Name).Returns("PlatformConfiguration");
            store.SetupGet(s => s.Paths).Returns(paths);
            return store.Object;
        }

        private void Answers<TRow>(Mock<IConfigurationGateway> gateway, Func<IReadOnlyList<TRow>> rows)
            => gateway
                .Setup(g => g.Execute<IEnumerable<TRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IDataCommand _, DataStoreTarget _, bool useCache, CancellationToken _) =>
                {
                    ReadAs.Add(Accessor.Current);
                    FromCache.Add(useCache);
                    return Fails
                        ? GenericResult<IEnumerable<TRow>>.Failure(new GenericMessage("store down"))
                        : GenericResult<IEnumerable<TRow>>.Success(rows());
                });
    }

    private sealed class CallerHolder : IAuthenticationContextAccessor
    {
        public IAuthenticationContext? Current { get; set; }
    }
}
