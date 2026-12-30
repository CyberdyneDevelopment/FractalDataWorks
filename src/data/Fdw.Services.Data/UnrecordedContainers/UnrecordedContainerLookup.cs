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
    private readonly ILogger<UnrecordedContainerLookup> _logger;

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
        ILogger<UnrecordedContainerLookup>? logger)
    {
        _judgment = judgment;
        _stores = stores;
        _connections = connections;
        _live = live;
        _builder = builder;
        _logger = logger ?? NullLogger<UnrecordedContainerLookup>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataContainer>> Resolve(
        Guid executionId, string dataStoreName, string pathName, string containerName, Result<IDataContainer> recorded, CancellationToken cancellationToken)
    {
        var judged = await _judgment.Judge(dataStoreName, pathName, containerName, cancellationToken).ConfigureAwait(false);
        if (!judged.HasSucceeded(out var judgedValue) || judgedValue is not { } standing)
            return judged.PassUp<IDataContainer>();

        if (!standing.MayLookUp)
            return recorded;

        var store = await _stores.Get(dataStoreName, ConfigurationLevels.WholeAggregate, new ChildNarrowing(
            typeof(DataContainerConfiguration), nameof(DataContainerConfiguration.Name), [containerName]), ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (store.IsCancelled) return store.PassUp<IDataContainer>();

        if (!store.HasSucceeded(out var storeValue) || storeValue is not { } slice)
            return Failed(store, cancellationToken);

        var found = await Discover(slice, pathName, containerName, standing.PathValue, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } table)
            return found.PassUp<IDataContainer>();

        var path = slice.Paths.FirstOrDefault(candidate => string.Equals(candidate.Name, pathName, StringComparison.Ordinal));
        if (path is null)
            return Failure.From(UnrecordedContainerLog<UnrecordedContainerLookup>.PathNotRead(_logger, pathName, dataStoreName, containerName));

        // The store is this read's own copy, composed for this call: the container is added to it, never to a record anyone else holds.
        path.Containers.Add(DiscoveredSchemaMerge.ContainerOf(table, containerName));
        var built = await _builder.BuildContainer(slice, pathName, containerName, cancellationToken).ConfigureAwait(false);
        if (built.HasSucceeded(out _))
            UnrecordedContainerLog<UnrecordedContainerLookup>.LookedUp(_logger, executionId, containerName, pathName, dataStoreName);

        return built;
    }

    // The table, read on the store's connection with the discovery option the connection chose.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IStorageContainer>> Discover(
        IDataStoreImplementationConfiguration store, string pathName, string containerName, string pathValue, CancellationToken cancellationToken)
    {
        var connectionId = DataStoreConnection.Of(store.Name, store.ConnectionId, store.Implementation, _logger);
        if (!connectionId.HasSucceeded(out var connectionIdValue))
            return connectionId.PassUp<IStorageContainer>();

        var connection = await _connections.Get(connectionIdValue, ConfigurationLevels.RecordOnly, cancellationToken).ConfigureAwait(false);
        if (connection.IsCancelled) return connection.PassUp<IStorageContainer>();

        if (!connection.HasSucceeded(out var connectionValue) || connectionValue is not { } configuration)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ConnectionFailures.Caused<IStorageContainer>(
                connection.WithoutValue(), UnrecordedContainerLog<UnrecordedContainerLookup>.ConnectionNotRead(_logger, store.Name, containerName, connection.NoValueReason().Message));
        }

        var chosen = DiscoveryChoice.Of(configuration, _logger);
        if (!chosen.HasSucceeded(out var chosenValue))
            return chosen.PassUp<IStorageContainer>();

        var (connectionType, option) = chosenValue;
        if (connectionType is not ISingleContainerDiscovery discovery)
            return Failure.From(UnrecordedContainerLog<UnrecordedContainerLookup>.KindCannotLookUp(_logger, containerName, store.Name, configuration.Name, configuration.Implementation));

        var live = await _live.Get(configuration.Name, cancellationToken).ConfigureAwait(false);
        if (live.IsCancelled) return live.PassUp<IStorageContainer>();

        if (!live.HasSucceeded(out var liveValue) || liveValue is not { } opened)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ConnectionFailures.Caused<IStorageContainer>(
                live.WithoutValue(), SchemaInformationLog<UnrecordedContainerLookup>.ConnectionBuildFailed(_logger, configuration.Name, live.NoValueReason().Message));
        }

        var read = await discovery.DiscoverContainer(opened, option, pathValue, containerName, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
            return read.PassUp<IStorageContainer>();

        return readValue is { } table
            ? Result<IStorageContainer>.Succeeded(table)
            : Failure.From(UnrecordedContainerLog<UnrecordedContainerLookup>.NotInStore(_logger, containerName, pathName, store.Name, pathValue));
    }

    [ReturnsResultCodes(91010)]
    [ReturnsCodesOfArgument(nameof(read))]
    private static Result<IDataContainer> Failed<T>(Result<T> read, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return read.PassUp<IDataContainer>();
    }
}
