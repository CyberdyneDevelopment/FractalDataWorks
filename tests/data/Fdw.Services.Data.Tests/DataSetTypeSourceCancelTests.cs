using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.DataContainers.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-7096: a read of a Simple, Compound or Federated data set whose source read was cancelled comes back as that cancel: not SourceContainerBuildFailed
/// (FDW-7031), not a connection failure, not FederatedRecordReadFailed, and not rows. Each test cancels one step of the source read over
/// <see cref="DataSetSourceStandIns"/>.
/// </summary>
/// <remarks>
/// The filter translation these types read by <c>Status.IsFailure</c> (FDW-7031) is not cancelled here: <see cref="Fdw.Services.Data.Execution.PredicatePushdownAnalyzer"/>
/// translates and decomposes a filter synchronously, takes no token and is a sealed type the context requires, so no translation can answer a cancel.
/// The cancellable steps around it are what these tests cover.
/// </remarks>
public sealed class DataSetTypeSourceCancelTests
{
    private readonly DataSetSourceStandIns _sources = new();

    private static DataSetSourceConfiguration Source(string name, string container, params (string Logical, string Physical)[] mappings) => new()
    {
        Name = name,
        SourceName = name,
        DataStoreName = "Store",
        PathValue = "dbo",
        ContainerName = container,
        Priority = container == "Order" ? 1 : 2,
        Mappings = [.. mappings.Select(m => new DataSetFieldMappingConfiguration
        {
            Id = Guid.CreateVersion7(), Name = m.Logical, LogicalFieldName = m.Logical, PhysicalFieldName = m.Physical,
        })],
    };

    private static IList<DataSetSourceConfiguration> JoinedSources() =>
    [
        Source("Orders", "Order", ("CustomerId", "cust_id"), ("OrderTotal", "total")),
        Source("Customers", "Customer", ("CustomerId", "id"), ("CustomerName", "name")),
    ];

    private static IList<DataSetJoinConfiguration> Join() =>
    [
        new DataSetJoinConfiguration
        {
            LeftSourceName = "Orders", RightSourceName = "Customers", JoinType = "Inner", Ordinal = 1,
            Columns = [new DataSetJoinColumnConfiguration { LeftFieldName = "CustomerId", RightFieldName = "CustomerId" }],
        },
    ];

    private Task<Result<IEnumerable<IDataRow>>> ReadSimple() =>
        new SimpleDataSetType().Execute<IEnumerable<IDataRow>>(
            _sources.Context(new SimpleDataSetConfiguration { Name = "Orders", Implementation = "Simple", Fields = [], Sources = [Source("Orders", "Order")] }),
            new QueryCommand<IDataRow>(),
            TestContext.Current.CancellationToken);

    private Task<Result<IEnumerable<IDataRow>>> ReadCompound() =>
        new CompoundDataSetType().Execute<IEnumerable<IDataRow>>(
            _sources.Context(new CompoundDataSetConfiguration
            {
                Name = "CustomerOrders",
                Implementation = "Compound",
                Sources = JoinedSources(),
                SourceCombination = "Join",
                Joins = Join(),
                Fields = [new DataSetFieldConfiguration { Name = "OrderTotal" }, new DataSetFieldConfiguration { Name = "CustomerName" }],
            }),
            new QueryCommand<IDataRow>(),
            TestContext.Current.CancellationToken);

    private Task<Result<IEnumerable<DataRecord>>> ReadFederated() =>
        new FederatedDataSetType().Execute<IEnumerable<DataRecord>>(
            _sources.Context(new FederatedDataSetConfiguration
            {
                Name = "CustomerOrders",
                Implementation = "Federated",
                FederationStrategy = "Sequential",
                Fields = [],
                Sources = [.. JoinedSources()],
                SourceCombination = "Join",
                Joins = Join(),
            }),
            new QueryCommand<DataRecord>(),
            TestContext.Current.CancellationToken);

    [Fact]
    public async Task ASimpleReadWhoseContainerReadWasCancelledPassesTheCancelUp()
    {
        _sources.CancelContainerRead("Order");

        Cancels.ShouldBeTheCancel((await ReadSimple()).WithoutValue());
    }

    [Fact]
    public async Task ASimpleReadWhoseConnectionLookupWasCancelledPassesTheCancelUp()
    {
        _sources.CancelConnectionLookup(DataSetSourceStandIns.OrdersConnection);

        Cancels.ShouldBeTheCancel((await ReadSimple()).WithoutValue());
    }

    [Fact]
    public async Task ASimpleReadTheSourceCancelledPassesTheCancelUp()
    {
        _sources.Connection[DataSetSourceStandIns.OrdersConnection]
            .Setup(c => c.Execute<IEnumerable<IDataRow>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancels.Of<IEnumerable<IDataRow>>());

        Cancels.ShouldBeTheCancel((await ReadSimple()).WithoutValue());
    }

    [Fact]
    public async Task ACompoundReadWhoseContainerReadWasCancelledPassesTheCancelUp()
    {
        _sources.CancelContainerRead("Order");

        Cancels.ShouldBeTheCancel((await ReadCompound()).WithoutValue());
    }

    [Fact]
    public async Task ACompoundReadWhoseConnectionLookupWasCancelledPassesTheCancelUp()
    {
        _sources.CancelConnectionLookup(DataSetSourceStandIns.OrdersConnection);

        Cancels.ShouldBeTheCancel((await ReadCompound()).WithoutValue());
    }

    [Fact]
    public async Task ACompoundReadTheStoreCancelledPassesTheCancelUp()
    {
        _sources.Connection[DataSetSourceStandIns.OrdersConnection]
            .Setup(c => c.Execute<IEnumerable<IDataRow>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancels.Of<IEnumerable<IDataRow>>());

        Cancels.ShouldBeTheCancel((await ReadCompound()).WithoutValue());
    }

    [Fact]
    public async Task AFederatedReadWhoseContainerReadWasCancelledPassesTheCancelUp()
    {
        _sources.CancelContainerRead("Order");

        Cancels.ShouldBeTheCancel((await ReadFederated()).WithoutValue());
    }

    [Fact]
    public async Task AFederatedReadWhoseConnectionLookupWasCancelledPassesTheCancelUp()
    {
        _sources.CancelConnectionLookup(DataSetSourceStandIns.OrdersConnection);

        Cancels.ShouldBeTheCancel((await ReadFederated()).WithoutValue());
    }

    [Fact]
    public async Task AFederatedReadWhoseRecordSourceOpenWasCancelledPassesTheCancelUp()
    {
        _sources.Connection[DataSetSourceStandIns.OrdersConnection].As<IRecordSourceConnection>()
            .Setup(c => c.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancels.Of<IRecordSource<DataRecord>>());

        Cancels.ShouldBeTheCancel((await ReadFederated()).WithoutValue());
    }

    [Fact]
    public async Task AFederatedReadWhoseRecordStreamEndsInACancelPassesTheCancelUpNotFederatedRecordReadFailed()
    {
        _sources.Connection[DataSetSourceStandIns.OrdersConnection].As<IRecordSourceConnection>()
            .Setup(c => c.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IRecordSource<DataRecord>>.Succeeded(new StatedRecords(Cancels.Of<DataRecord>())));

        Cancels.ShouldBeTheCancel((await ReadFederated()).WithoutValue());
    }
}
