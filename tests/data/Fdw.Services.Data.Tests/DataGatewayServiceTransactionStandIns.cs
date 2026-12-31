using System.Threading;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Limits;
using Fdw.Services.Data.Transformations;
using Fdw.Services.Descriptions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-7096: the stand-ins a transaction through the DataGatewayService needs: the connection provider, a transactional connection, the transaction it opens
/// and the store provider that resolves a container for a command in it. Every stand-in is strict; a test changes one answer to a cancel. By default
/// the store is not the host's, the connection is found, the transaction opens and the container resolves.
/// </summary>
internal sealed class DataGatewayServiceTransactionStandIns
{
    /// <summary>The connection, and the data store a command in the transaction targets.</summary>
    public const string Store = "Store";

    /// <summary>The target of a command in the transaction.</summary>
    public static readonly DataStoreTarget Target = new(Store, "dbo", "Orders");

    /// <summary>Initializes a new instance of the <see cref="DataGatewayServiceTransactionStandIns"/> class.</summary>
    public DataGatewayServiceTransactionStandIns()
    {
        Transaction.SetupGet(t => t.IsActive).Returns(true);
        Connection.Setup(c => c.BeginTransaction(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IDataConnectionTransaction>.Succeeded(Transaction.Object));
        Connections.Setup(c => c.Get<IDataConnection>(Store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IDataConnection>.Succeeded(Connection.Object));
        Stores.Setup(s => s.GetReference(Store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<DataStoreReference>.Succeeded(new DataStoreReference(Store, null, false)));
        Stores.Setup(s => s.Get(Store, "dbo", "Orders", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IDataContainer>.Succeeded(Container.Object));
    }

    /// <summary>Gets the connection provider the gateway asks for the connection.</summary>
    public Mock<IDataConnectionProvider> Connections { get; } = new(MockBehavior.Strict);

    /// <summary>Gets the transactional connection.</summary>
    public Mock<ITransactionalDataConnection> Connection { get; } = new(MockBehavior.Strict);

    /// <summary>Gets the transaction the connection opens.</summary>
    public Mock<IDataConnectionTransaction> Transaction { get; } = new(MockBehavior.Strict);

    /// <summary>Gets the store provider that resolves the container of a command in the transaction.</summary>
    public Mock<IDataStoreProvider> Stores { get; } = new(MockBehavior.Strict);

    /// <summary>Gets the container the store provider resolves.</summary>
    public Mock<IDataContainer> Container { get; } = new(MockBehavior.Strict);

    /// <summary>The gateway under test, over these stand-ins.</summary>
    public DataGatewayService Gateway()
    {
        var gateways = new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict);
        return new DataGatewayService(
            NullLoggerFactory.Instance,
            Connections.Object,
            new Mock<IPlatformConnectionProvider>(MockBehavior.Strict).Object,
            new Mock<IDataSetConfigurationProvider>(MockBehavior.Strict).Object,
            new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>(MockBehavior.Strict).Object,
            new Mock<IConnectionLimitResolver>(MockBehavior.Strict).Object,
            new ConnectionLimitCounterStore(),
            new FieldMappingTransformationResolver(
                gateways.Object,
                new TransformationConfigurationProvider(
                    NullLogger<TransformationConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "transform", "Transformation",
                    // No transformation is read or written in a transaction, so its descriptions are never asked.
                    new Mock<IDescriptionWriter>(MockBehavior.Strict).Object, new Mock<IDescriptionQueries>(MockBehavior.Strict).Object, Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded())))),
            dataStoreProvider: Stores.Object);
    }
}
