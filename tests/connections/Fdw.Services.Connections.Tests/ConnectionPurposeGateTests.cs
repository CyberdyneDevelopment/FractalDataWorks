using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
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

    private sealed class Fixture
    {
        public Fixture()
        {
            Accessor = new CallerHolder { Current = new Mock<IAuthenticationContext>().Object };
            var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
            Answers(gateway, () => Grants);
            Answers(gateway, () => Names);
            gateway.SetupGet(g => g.DataStores).Returns(() => [Store()]);
            var gateways = new Mock<IConfigurationGatewayProvider>();
            gateways.Setup(provider => provider.Get("PlatformConfiguration")).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
            Gate = new ConnectionPurposeGate(gateways.Object, "PlatformConfiguration", Declared.Object, Accessor, NullLogger<ConnectionPurposeGate>.Instance);
        }

        public ConnectionPurposeGate Gate { get; }

        public Mock<IDeclaredDocumentRecordConnectionProvider> Declared { get; } = new();

        public CallerHolder Accessor { get; }

        public List<IAuthenticationContext?> ReadAs { get; } = [];

        public List<bool> FromCache { get; } = [];

        public IReadOnlyList<ConnectionGrantPurposeConfiguration> Grants { get; init; } = [];

        public IReadOnlyList<ConnectionNameConfiguration> Names { get; init; } = [];

        public bool Fails { get; init; }

        public IReadOnlyList<string> Declares { get; init; } = [];

        private IDataStore Store()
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
