using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Data.DataStores;

namespace Fdw.Services.Data;

/// <summary>
/// Looks a table that is not recorded up for a pipeline run (FDW-7988): judged first, then read on the store's own connection, then built by the store's own
/// builder for that run only. Nothing it reads or builds is written anywhere.
/// </summary>
/// <remarks>
/// The data store provider asks only inside a run, only for a store the host did not declare, and only when the recorded read answered "not there". A table the
/// judgment refuses answers the recorded read's own failure, in the words a recorded read has always used. A table the connection does not hold is a coded
/// failure; a read that broke is returned as it is; a cancel is passed up.
/// </remarks>
internal sealed class UnrecordedContainerLookup : IUnrecordedContainerLookup
{
    private readonly IUnrecordedContainerJudgment _judgment;
    private readonly IDataStoreConfigurationProvider _stores;
    private readonly IConnectionConfigurationProvider _connections;
    private readonly IConnectionProvider _live;
    private readonly ConfiguredDataStoreProvider _builder;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="UnrecordedContainerLookup"/> class.</summary>
    /// <param name="judgment">Judges the table.</param>
    /// <param name="stores">Reads the store, which the table is added to for the run.</param>
    /// <param name="connections">Reads the store's connection.</param>
    /// <param name="live">Opens the connection the table is read through.</param>
    /// <param name="builder">Builds the container as a recorded one is built.</param>
    /// <param name="logger">The logger.</param>
    internal UnrecordedContainerLookup(
        IUnrecordedContainerJudgment judgment,
        IDataStoreConfigurationProvider stores,
        IConnectionConfigurationProvider connections,
        IConnectionProvider live,
        ConfiguredDataStoreProvider builder,
        ILogger? logger)
    {
        _judgment = judgment;
        _stores = stores;
        _connections = connections;
        _live = live;
        _builder = builder;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IDataContainer>> Resolve(
        Guid executionId, string dataStoreName, string pathName, string containerName, IGenericResult<IDataContainer> recorded, CancellationToken cancellationToken)
    {
        var judged = await _judgment.Judge(dataStoreName, pathName, containerName, cancellationToken).ConfigureAwait(false);
        if (judged.IsFailure || judged.Value is not { } standing)
            return judged.ToNewResult<IDataContainer>();

        if (!standing.MayLookUp)
            return recorded;

        var store = await _stores.Get(dataStoreName, ConfigurationLevels.WholeAggregate, new ChildNarrowing(
            typeof(DataContainerConfiguration), nameof(DataContainerConfiguration.Name), [containerName]), ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (store.IsFailure || store.Value is not { } slice)
            return Failed(store, cancellationToken);

        var found = await Discover(slice, pathName, containerName, standing.PathValue, cancellationToken).ConfigureAwait(false);
        if (found.IsFailure || found.Value is not { } table)
            return found.ToNewResult<IDataContainer>();

        var path = slice.Paths.FirstOrDefault(candidate => string.Equals(candidate.Name, pathName, StringComparison.Ordinal));
        if (path is null)
            return GenericResult<IDataContainer>.Failure(UnrecordedContainerLog.PathNotRead(_logger, pathName, dataStoreName, containerName));

        // The store is this read's own copy, composed for this call: the container is added to it, never to a record anyone else holds.
        path.Containers.Add(DiscoveredSchemaMerge.ContainerOf(table, containerName));
        var built = await _builder.BuildContainer(slice, pathName, containerName, cancellationToken).ConfigureAwait(false);
        if (built.IsSuccess)
            UnrecordedContainerLog.LookedUp(_logger, executionId, containerName, pathName, dataStoreName);

        return built;
    }

    // The table, read on the store's connection with the discovery option the connection chose.
    private async Task<IGenericResult<IStorageContainer>> Discover(
        IDataStoreImplementationConfiguration store, string pathName, string containerName, string pathValue, CancellationToken cancellationToken)
    {
        var connectionId = DataStoreConnection.Of(store.Name, store.ConnectionId, store.Implementation, _logger);
        if (connectionId.IsFailure)
            return connectionId.ToNewResult<IStorageContainer>();

        var connection = await _connections.Get(connectionId.Value, ConfigurationLevels.RecordOnly, cancellationToken).ConfigureAwait(false);
        if (connection.IsFailure || connection.Value is not { } configuration)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ConnectionFailures.Caused<IStorageContainer>(
                connection, UnrecordedContainerLog.ConnectionNotRead(_logger, store.Name, containerName, connection.NoValueReason().Message));
        }

        var chosen = DiscoveryChoice.Of(configuration, _logger);
        if (chosen.IsFailure)
            return chosen.ToNewResult<IStorageContainer>();

        var (connectionType, option) = chosen.Value;
        if (connectionType is not ISingleContainerDiscovery discovery)
            return GenericResult<IStorageContainer>.Failure(
                UnrecordedContainerLog.KindCannotLookUp(_logger, containerName, store.Name, configuration.Name, configuration.Implementation));

        var live = await _live.Get(configuration.Name, cancellationToken).ConfigureAwait(false);
        if (live.IsFailure || live.Value is not { } opened)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ConnectionFailures.Caused<IStorageContainer>(
                live, SchemaInformationLog.ConnectionBuildFailed(_logger, configuration.Name, live.NoValueReason().Message));
        }

        var read = await discovery.DiscoverContainer(opened, option, pathValue, containerName, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
            return read.ToNewResult<IStorageContainer>();

        return read.Value is { } table
            ? GenericResult<IStorageContainer>.Success(table)
            : GenericResult<IStorageContainer>.Failure(UnrecordedContainerLog.NotInStore(_logger, containerName, pathName, store.Name, pathValue));
    }

    private static IGenericResult<IDataContainer> Failed<T>(IGenericResult<T> read, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return read.ToNewResult<IDataContainer>();
    }
}
