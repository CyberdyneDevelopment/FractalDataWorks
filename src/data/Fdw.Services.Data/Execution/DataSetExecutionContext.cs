using Fdw.Configuration;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Execution;

/// <summary>
/// Concrete execution context handed to a dataset strategy (<see cref="SimpleDataSetType"/>,
/// <see cref="CompoundDataSetType"/>, <see cref="FederatedDataSetType"/>) so it can pull and join the
/// dataset's sources without taking a constructor dependency.
/// </summary>
/// <remarks>
/// Why: dataset strategy type-options are module-init singletons with a parameterless constructor and
/// no DI. <see cref="DataGatewayService"/> (which DOES have the providers injected) builds this per
/// call and the strategy downcasts <see cref="IDataSetExecutionContext"/> to read these members. The
/// strategies are stateless — every dependency they need for a single execution lives here.
/// </remarks>
public sealed class DataSetExecutionContext : IDataSetExecutionContext
{
    /// <summary>Initializes a new instance of the <see cref="DataSetExecutionContext"/> class.</summary>
    /// <param name="config">The resolved (composed) dataset configuration to execute against.</param>
    /// <param name="connectionProvider">Resolves named <see cref="IDataConnection"/> instances.</param>
    /// <param name="dataStoreProvider">Resolves containers via the DataStore → Path → Container tree.</param>
    /// <param name="pushdown">Translates logical filters to physical for predicate pushdown.</param>
    /// <param name="fieldTransformations">Resolves the transformation chains attached to a source's field mappings.</param>
    /// <param name="logger">Logger for execution diagnostics.</param>
    /// <param name="reader">Who reads the data set; every source is judged for this reader (FDW-11100).</param>
    /// <param name="gateway">The gateway this execution runs for, which a kind that reads other data sets through it needs (optional).</param>
    /// <param name="graphRunner">What runs the graph of a Graph data set (optional; a host that does not register one cannot read a Graph data set).</param>
    /// <param name="federation">The FDW-level federation settings (optional; without them a Federated data set that states no strategy is refused).</param>
    /// <param name="joinPolicy">How this server's joins in memory match text (FDW-8053); a join in memory run without it is refused.</param>
    public DataSetExecutionContext(
        IDataSetImplementationConfiguration config,
        IDataConnectionProvider connectionProvider,
        IDataStoreProvider dataStoreProvider,
        PredicatePushdownAnalyzer pushdown,
        FieldMappingTransformationResolver fieldTransformations,
        ILogger logger,
        ContainerReader reader,
        IDataGateway? gateway = null,
        IGraphDataSetRunner? graphRunner = null,
        FederationSettings? federation = null,
        Fdw.Data.Abstractions.IInMemoryJoinPolicy? joinPolicy = null)
    {
        JoinPolicy = joinPolicy;
        Federation = federation;
        FieldTransformations = fieldTransformations;
        Config = config;
        ConnectionProvider = connectionProvider;
        DataStoreProvider = dataStoreProvider;
        Pushdown = pushdown;
        Logger = logger;
        Reader = reader;
        Gateway = gateway;
        GraphRunner = graphRunner;
    }

    /// <inheritdoc />
    IGenericConfiguration IDataSetExecutionContext.Configuration => Config;

    /// <summary>Gets the resolved (composed) dataset configuration this execution runs against.</summary>
    public IDataSetImplementationConfiguration Config { get; }

    /// <summary>Gets the provider that resolves named connections.</summary>
    public IDataConnectionProvider ConnectionProvider { get; }

    /// <summary>Gets the provider that resolves containers from the DataStore tree.</summary>
    public IDataStoreProvider DataStoreProvider { get; }

    /// <summary>Gets the predicate-pushdown analyzer for logical→physical filter translation.</summary>
    public PredicatePushdownAnalyzer Pushdown { get; }

    /// <summary>Gets the FDW-level federation settings, or null when the host registers none (FDW-6806).</summary>
    public FederationSettings? Federation { get; }

    /// <summary>Gets how this server's joins in memory match text (FDW-8053); null where the context was built without it, and a join in memory is then refused.</summary>
    public Fdw.Data.Abstractions.IInMemoryJoinPolicy? JoinPolicy { get; }

    /// <summary>Gets the resolver for the transformation chains attached to a source's field mappings.</summary>
    public FieldMappingTransformationResolver FieldTransformations { get; }

    /// <summary>Gets the execution logger.</summary>
    public ILogger Logger { get; }

    /// <summary>Gets who reads the data set; a kind asks <see cref="ContainerReads"/> with it before it opens a source.</summary>
    public ContainerReader Reader { get; }

    /// <summary>Gets the gateway this execution runs for; null when the caller of the context did not state one.</summary>
    public IDataGateway? Gateway { get; }

    /// <summary>Gets what runs the graph of a Graph data set; null when the host registered none.</summary>
    public IGraphDataSetRunner? GraphRunner { get; }
}
