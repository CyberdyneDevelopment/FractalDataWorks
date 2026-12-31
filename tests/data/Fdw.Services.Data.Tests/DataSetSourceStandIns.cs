using System;
using System.Collections.Generic;
using System.Threading;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.DataContainers.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-7096: the sources a Simple, Compound or Federated data set reads, as strict stand-ins that answer real results: the store provider that
/// resolves each source's container (<c>Order</c> and <c>Customer</c> in the store <c>Store</c>, path <c>dbo</c>), the connection provider, one
/// connection per container that runs a query (no rows) and opens a record source (no records), and a field-mapping resolver whose gateway holds no
/// transformations. A test changes one answer to a cancel and runs the data set's own type over <see cref="Context"/>.
/// </summary>
internal sealed class DataSetSourceStandIns
{
    /// <summary>The connection the <c>Order</c> container's store reaches it by.</summary>
    public static readonly Guid OrdersConnection = Guid.Parse("7096d5e7-0000-0000-0000-000000000001");

    /// <summary>The connection the <c>Customer</c> container's store reaches it by.</summary>
    public static readonly Guid CustomersConnection = Guid.Parse("7096d5e7-0000-0000-0000-000000000002");

    /// <summary>Initializes a new instance of the <see cref="DataSetSourceStandIns"/> class.</summary>
    public DataSetSourceStandIns()
    {
        Serve("Order", OrdersConnection);
        Serve("Customer", CustomersConnection);
    }

    /// <summary>Gets the store provider every source's container is resolved by.</summary>
    public Mock<IDataStoreProvider> Stores { get; } = new(MockBehavior.Strict);

    /// <summary>Gets the connection provider every source's connection is found by.</summary>
    public Mock<IDataConnectionProvider> Connections { get; } = new(MockBehavior.Strict);

    /// <summary>Gets the connection of each container, by its connection id.</summary>
    public Dictionary<Guid, Mock<IDataConnection>> Connection { get; } = [];

    /// <summary>Makes every read of a container answer the cancel.</summary>
    /// <param name="container">The container.</param>
    public void CancelContainerRead(string container)
    {
        Stores.Setup(s => s.Get("Store", "dbo", container, It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Of<IDataContainer>());
        Stores.Setup(s => s.Get("Store", "dbo", container, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancels.Of<IDataContainer>());
    }

    /// <summary>Makes the lookup of a connection answer the cancel.</summary>
    /// <param name="connectionId">The connection.</param>
    public void CancelConnectionLookup(Guid connectionId)
        => Connections.Setup(c => c.Get(connectionId, It.IsAny<CancellationToken>())).ReturnsAsync(Cancels.Of<IDataConnection>());

    /// <summary>The context a data set type runs in, over these stand-ins.</summary>
    /// <param name="config">The data set.</param>
    public DataSetExecutionContext Context(IDataSetImplementationConfiguration config)
    {
        var gateway = new Mock<IConfigurationGateway>(MockBehavior.Strict);
        gateway.Setup(g => g.Execute<IEnumerable<FieldMappingTransformationConfiguration>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<FieldMappingTransformationConfiguration>>.Succeeded([]));
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        var resolver = new FieldMappingTransformationResolver(
            gateways.Object,
            new TransformationConfigurationProvider(
                NullLogger<TransformationConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "transform", "Transformation",
                TransformationDescriptionDoubles.Writer(), TransformationDescriptionDoubles.Queries(), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded()))));

        return new DataSetExecutionContext(
            config, Connections.Object, Stores.Object, new PredicatePushdownAnalyzer(NullLogger<PredicatePushdownAnalyzer>.Instance), resolver, NullLogger.Instance, new ContainerReader(null, null, null));
    }

    private void Serve(string container, Guid connectionId)
    {
        var found = new Mock<IDataContainer>(MockBehavior.Strict);
        found.Setup(c => c.Name).Returns(container);
        found.Setup(c => c.Schema.Fields).Returns([]);
        found.Setup(c => c.Parent.Name).Returns("dbo");
        found.Setup(c => c.Parent.Store.ConnectionId).Returns(connectionId);
        found.Setup(c => c.Parent.Store.Paths).Returns([]);
        Stores.Setup(s => s.Get("Store", "dbo", container, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataContainer>.Succeeded(found.Object));
        Stores.Setup(s => s.Get("Store", "dbo", container, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataContainer>.Succeeded(found.Object));

        var connection = new Mock<IDataConnection>(MockBehavior.Strict);
        connection.Setup(c => c.Execute<IEnumerable<IDataRow>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<IDataRow>>.Succeeded([]));
        connection.As<IRecordSourceConnection>()
            .Setup(c => c.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IRecordSource<DataRecord>>.Succeeded(new StatedRecords()));
        Connection[connectionId] = connection;
        Connections.Setup(c => c.Get(connectionId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataConnection>.Succeeded(connection.Object));
    }
}
