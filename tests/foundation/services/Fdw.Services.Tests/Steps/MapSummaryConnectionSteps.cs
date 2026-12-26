using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Descriptions;
using Fdw.Services.Tests.Workspaces.Map;
using Fdw.Services.Workspaces.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// The steps of MapSummaryConnections.feature (FDW-8515): the map summary counts over a real <see cref="ConnectionConfigurationProvider"/>
/// whose store is stood in for; the other kinds' lists are stood in for.
/// </summary>
[Binding]
internal sealed class MapSummaryConnectionSteps
{
    private const string StoreName = "PlatformConfiguration";
    private const string SchemaName = "conn";
    private const string TableName = "Connection";
    private const string Unreadable = "the connection table cannot be read";

    private int _held;
    private bool _unreadable;
    private IGenericResult<MapSummaryResponse>? _summary;

    [Given("a connection table holding {int} connections")]
    public void Holding(int connections) => _held = connections;

    [Given("a connection table that cannot be read")]
    public void CannotBeRead() => _unreadable = true;

    [When("the map summary of everything is counted over the connection provider")]
    public async Task Counted()
    {
        var held = new Dictionary<string, IReadOnlyCollection<Guid>>(StringComparer.Ordinal) { [MapKinds.DataStore] = [] };
        var counts = new MapKindCounts(new MapCountProviders(
            Listing<DomainConfiguration>(total: 0),
            Listing<DataStoreDomainConfiguration>(total: 0),
            Listing<DomainConfiguration>(total: 0),
            Connections(),
            Listing<DomainConfiguration>(total: 0),
            Listing<DomainConfiguration>(total: 0)));

        _summary = await MapSummaryReader.Count(new DomainOnlyMapSelection(held: held), counts, NullLogger.Instance, TestContext.Current.CancellationToken);
    }

    [Then("the map summary counts {int} connections")]
    public void Counts(int connections)
    {
        var summary = Summary();
        summary.IsSuccess.ShouldBeTrue(summary.CurrentMessage);
        summary.Value.ShouldNotBeNull().Nodes[MapKinds.Connection].ShouldBe(connections);
    }

    [Then("the map summary fails with the connection table's own failure")]
    public void FailsWithTheTablesFailure()
    {
        var summary = Summary();
        summary.IsFailure.ShouldBeTrue();
        summary.CurrentMessage.ShouldBe(Unreadable);
    }

    private IGenericResult<MapSummaryResponse> Summary() => _summary.ShouldNotBeNull();

    // The provider the host registers, over a gateway that answers the two reads of a page: the domain rows and their total.
    private ConnectionConfigurationProvider Connections()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([ConnectionStore()]);
        gateway
            .Setup(g => g.Execute<IEnumerable<ConnectionDomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _unreadable
                ? GenericResult<IEnumerable<ConnectionDomainConfiguration>>.Failure(new GenericMessage(Unreadable))
                : GenericResult<IEnumerable<ConnectionDomainConfiguration>>.Success(Rows().Take(2).ToList()));
        gateway
            .Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(
                [new Dictionary<string, object?>(StringComparer.Ordinal) { [ConfigurationCommandBase<ConnectionDomainConfiguration>.CountColumn] = _held }]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get(StoreName)).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));

        return new ConnectionConfigurationProvider(
            NullLogger<ConnectionConfigurationProvider>.Instance, gateways.Object, StoreName, SchemaName, TableName, new Lazy<Fdw.Services.Configuration.IConfigurationPlacement>(() => new Fdw.Services.Configuration.UnavailablePlacement()),
            new Mock<IDescriptionWriter>(MockBehavior.Strict).Object, new Mock<IDescriptionQueries>().Object, new Fdw.Services.Configuration.UnavailableAppLinks(),
            new Lazy<Fdw.Services.Connections.Abstractions.IConnectionPurposeGate>(Mock.Of<Fdw.Services.Connections.Abstractions.IConnectionPurposeGate>));
    }

    private IEnumerable<ConnectionDomainConfiguration> Rows()
        => Enumerable.Range(1, _held).Select(number => new ConnectionDomainConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = $"connection-{number}",
            Domain = TableName,
            Implementation = "MsSql",
        });

    private static IDataStore ConnectionStore()
    {
        var field = new Mock<IDataField>();
        field.SetupGet(f => f.Name).Returns(nameof(DomainConfiguration.Id));
        var keyField = new Mock<IContainerKeyField>();
        keyField.SetupGet(k => k.LocalField).Returns(field.Object);
        var key = new Mock<IContainerKey>();
        key.SetupGet(k => k.KeyFields).Returns([keyField.Object]);
        var container = new Mock<IDataContainer>();
        container.SetupGet(c => c.Name).Returns(TableName);
        container.SetupGet(c => c.Keys).Returns([key.Object]);
        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Container(TableName)).Returns(GenericResult<IDataContainer>.Success(container.Object));
        var store = new Mock<IDataStore>();
        store.SetupGet(s => s.Name).Returns(StoreName);
        store.Setup(s => s.Path(SchemaName)).Returns(GenericResult<IDataNodePath>.Success(path.Object));
        return store.Object;
    }

    private static IDomainRecordProvider<TDomain> Listing<TDomain>(int total)
        where TDomain : DomainConfiguration
    {
        var records = new Mock<IDomainRecordProvider<TDomain>>();
        records
            .Setup(r => r.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ConfigurationPage<TDomain>>.Success(
                new ConfigurationPage<TDomain>(0, 1, false, _ => AsyncEnumerable.Empty<TDomain>(), total)));
        return records.Object;
    }
}
