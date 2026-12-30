using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Messages;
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
/// The one place a connection's schema is discovered, and the one place what discovery finds is
/// added to a data store.
/// </summary>
/// <remarks>
/// <para>
/// Every discovery runs the option the connection chose
/// (<see cref="IConnectionImplementationConfiguration.SchemaDiscovery"/>), after checking that its
/// connection type offers that option and performs it. A connection whose option is <c>None</c> is
/// refused rather than reported as an empty store.
/// </para>
/// <para>
/// GetSchema is the stored-first path: if a DataStore already exists for the connection, it is
/// returned as it is. Otherwise discovery runs and the store is saved before returning.
/// RefreshSchema always re-discovers, enabling the UI "Re-discover" action.
/// </para>
/// <para>
/// What discovery finds is merged into the store additively (<see cref="DiscoveredSchemaMerge"/>)
/// and the store is saved once, through the DataStore domain.
/// </para>
/// </remarks>
public sealed class SchemaInformationService : ISchemaInformationService
{
    private readonly IConnectionProvider _connectionProvider;
    private readonly ConnectionConfigurationProvider _configProvider;
    private readonly IDataStoreConfigurationProvider _dataStoreProvider;
    private readonly IDataStoreWrites _writes;
    private readonly ILogger<SchemaInformationService> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="SchemaInformationService"/>.
    /// </summary>
    /// <param name="connectionProvider">Opens the connection discovery reads through.</param>
    /// <param name="configProvider">Reads the connection's configuration.</param>
    /// <param name="dataStoreProvider">Reads data stores and creates a new one.</param>
    /// <param name="writes">Changes a data store that exists, each path and container it touches decided at its owner's scope or the store's (FDW-6968).</param>
    /// <param name="logger">The logger.</param>
    public SchemaInformationService(
        IConnectionProvider connectionProvider,
        ConnectionConfigurationProvider configProvider,
        IDataStoreConfigurationProvider dataStoreProvider,
        IDataStoreWrites writes,
        ILogger<SchemaInformationService>? logger = null)
    {
        _connectionProvider = connectionProvider;
        _configProvider = configProvider;
        _dataStoreProvider = dataStoreProvider;
        _writes = writes;
        _logger = logger ?? NullLogger<SchemaInformationService>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<SchemaInformation>> GetSchema(
        string connectionName,
        DataStoreDiscoveryOptions options,
        CancellationToken cancellationToken = default)
    {
        SchemaInformationLog<SchemaInformationService>.GetSchemaStarted(_logger, connectionName);

        var config = await ResolveConnectionConfig(connectionName, cancellationToken).ConfigureAwait(false);
        if (!config.HasSucceeded(out var connectionValue) || connectionValue is not { } connection)
            return config.PassUp<SchemaInformation>();

        // A store that already exists for the connection is its schema, whether discovery built it or
        // it was declared by hand; only a connection with no store has to discover.
        var stored = await FindStoreFor(connection, cancellationToken).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var dataStore) || dataStore is null)
        {
            if (!stored.IsNone)
                return stored.PassUp<SchemaInformation>();

            SchemaInformationLog<SchemaInformationService>.CacheMiss(_logger, connectionName);
            return await DiscoverAndPersist(connection, options, refresh: false, cancellationToken).ConfigureAwait(false);
        }

        SchemaInformationLog<SchemaInformationService>.CacheHit(_logger, connectionName, dataStore.Name);
        return Result<SchemaInformation>.Succeeded(new SchemaInformation(dataStore, connection.Id));
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<SchemaInformation>> RefreshSchema(
        string connectionName,
        DataStoreDiscoveryOptions options,
        CancellationToken cancellationToken = default)
    {
        SchemaInformationLog<SchemaInformationService>.RefreshStarted(_logger, connectionName);

        var config = await ResolveConnectionConfig(connectionName, cancellationToken).ConfigureAwait(false);
        if (!config.HasSucceeded(out var connectionValue) || connectionValue is not { } connection)
            return config.PassUp<SchemaInformation>();

        return await DiscoverAndPersist(connection, options, refresh: true, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<IStorageContainer>>> DiscoverContainers(
        string connectionName,
        DataStoreDiscoveryOptions options,
        CancellationToken cancellationToken = default)
    {
        var config = await ResolveConnectionConfig(connectionName, cancellationToken).ConfigureAwait(false);
        if (!config.HasSucceeded(out var connectionValue) || connectionValue is not { } connection)
            return config.PassUp<IReadOnlyList<IStorageContainer>>();

        return await Discover(connection, options, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataStoreSchemaImportResult>> DiscoverInto(
        IDataStoreImplementationConfiguration store,
        DataStoreDiscoveryOptions options,
        bool refresh,
        CancellationToken cancellationToken = default)
    {
        // Discovery reads the store's connection, so an abstract store, which has none, is refused by name (FDW-8723).
        var connectionId = DataStoreConnection.Of(store.Name, store.ConnectionId, store.Implementation, _logger);
        if (!connectionId.HasSucceeded(out var connectionIdValue))
            return connectionId.PassUp<DataStoreSchemaImportResult>();

        // A failed read is passed up with its own code; only a connection that is not there answers ConnectionConfigNotFound (FDW-8952).
        var config = (await _configProvider.Get(connectionIdValue!, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(
                SchemaInformationLog<SchemaInformationService>.ConnectionConfigNotFound(_logger, connectionIdValue!.ToString())));
        if (!config.HasSucceeded(out var configValue))
            return config.PassUp<DataStoreSchemaImportResult>();

        return await DiscoverIntoStore(store, configValue!, options, refresh, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IConnectionImplementationConfiguration>> ResolveConnectionConfig(
        string connectionName,
        CancellationToken cancellationToken)
    {
        // A failed read is passed up with its own code; only a connection that is not there answers ConnectionConfigNotFound (FDW-8952).
        return (await _configProvider.Get(connectionName, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(
                SchemaInformationLog<SchemaInformationService>.ConnectionConfigNotFound(_logger, connectionName)));
    }

    // The store already built for this connection, or none (a None). A failed read is a failure, not "none":
    // treating it as none would create a second store for the same connection.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IDataStoreImplementationConfiguration>> FindStoreFor(
        IConnectionImplementationConfiguration connection,
        CancellationToken cancellationToken)
    {
        var stores = await _dataStoreProvider.Get(cancellationToken).ConfigureAwait(false);
        if (!stores.HasSucceeded(out var storeValues))
            return stores.PassUp<IDataStoreImplementationConfiguration>();

        var found = storeValues!.FirstOrDefault(ds => ds.ConnectionId == connection.Id);
        return found is null
            ? Result<IDataStoreImplementationConfiguration>.NoValue()
            : Result<IDataStoreImplementationConfiguration>.Succeeded(found);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<SchemaInformation>> DiscoverAndPersist(
        IConnectionImplementationConfiguration connection,
        DataStoreDiscoveryOptions options,
        bool refresh,
        CancellationToken cancellationToken)
    {
        var store = await ResolveOrCreateDataStore(connection, cancellationToken).ConfigureAwait(false);
        if (!store.HasSucceeded(out var storeValue))
            return store.PassUp<SchemaInformation>();

        var (target, isNew) = storeValue!;

        // Refused before the source is opened, not after the work is done (FDW-4459).
        var permitted = isNew ? Result.Succeeded() : await _dataStoreProvider.PermitWrite(target.Id, cancellationToken).ConfigureAwait(false);
        if (!permitted.IsSuccess)
            return permitted.PassUp<SchemaInformation>();

        var merged = await DiscoverIntoStore(
            target, connection, options, refresh, cancellationToken).ConfigureAwait(false);
        if (!merged.HasSucceeded(out var added) || added is null)
            return merged.PassUp<SchemaInformation>();

        SchemaDiscoveryLog<SchemaInformationService>.PersistingDataStore(_logger, target.Name, connection.Id);
        var saved = await Persist(target, isNew, cancellationToken).ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            LogSaveFailure(target.Name, saved.CurrentMessage);
            return saved.PassUp<SchemaInformation>();
        }

        SchemaDiscoveryLog<SchemaInformationService>.PersistCompleted(_logger, target.Name, added.PathsAdded, added.ContainersAdded, added.FieldsAdded);

        // A failed read is passed up with its own code; only a store that is not there answers DataStoreNotFoundAfterDiscovery (FDW-8952).
        var reloaded = (await _dataStoreProvider.Get(target.Name, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(
                SchemaInformationLog<SchemaInformationService>.DataStoreNotFoundAfterDiscovery(_logger, connection.Name)));
        if (!reloaded.HasSucceeded(out var reloadedValue))
            return reloaded.PassUp<SchemaInformation>();

        SchemaInformationLog<SchemaInformationService>.DiscoverySucceeded(_logger, connection.Name, reloadedValue!.Name);
        return DiscoveryWarnings.Carry(new SchemaInformation(reloadedValue!, connection.Id), merged.Messages);
    }

    // A store found for the connection is changed, which asks whether the caller's tenant may change it and never brings back a store deleted since it was read; a store
    // made for the connection is created in the caller's own tenant, and refused rather than written over a same-named store it did not find (FDW-4459).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Persist(IDataStoreImplementationConfiguration target, bool isNew, CancellationToken cancellationToken)
    {
        if (!isNew)
            return await _writes.UpdateStore(target, cancellationToken).ConfigureAwait(false);

        return await _dataStoreProvider.Create(target, target.Domain, target.Implementation, target.Name, cancellationToken).ConfigureAwait(false);
    }

    private void LogSaveFailure(string dataStoreName, string? upstreamError)
    {
        if (upstreamError is not null)
            SchemaDiscoveryLog<SchemaInformationService>.PersistFailed(_logger, dataStoreName, upstreamError);
        else
            SchemaDiscoveryLog<SchemaInformationService>.DataStoreSaveFailed(_logger, dataStoreName);
    }

    // The store to discover into and whether it is new: carried out so the save does not infer it from an empty Id.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(IDataStoreImplementationConfiguration Store, bool IsNew)>> ResolveOrCreateDataStore(
        IConnectionImplementationConfiguration connection,
        CancellationToken cancellationToken)
    {
        var found = await FindStoreFor(connection, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var existing) || existing is null)
        {
            if (!found.IsNone)
                return found.PassUp<(IDataStoreImplementationConfiguration Store, bool IsNew)>();

            // Why these: the first save writes the domain row from them. The store is named for its
            // connection and is the kind the connection is.
            return Result<(IDataStoreImplementationConfiguration Store, bool IsNew)>.Succeeded((new DataStoreImplementationConfiguration
            {
                Name = connection.Name,
                Domain = "DataStore",
                Implementation = connection.Implementation,
                ConnectionId = connection.Id,
            }, true));
        }

        SchemaDiscoveryLog<SchemaInformationService>.ExistingDataStoreFound(_logger, existing.Name, existing.Id);
        return Result<(IDataStoreImplementationConfiguration Store, bool IsNew)>.Succeeded((existing, false));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DataStoreSchemaImportResult>> DiscoverIntoStore(
        IDataStoreImplementationConfiguration store,
        IConnectionImplementationConfiguration connection,
        DataStoreDiscoveryOptions options,
        bool refresh,
        CancellationToken cancellationToken)
    {
        var discovered = await Discover(connection, options, cancellationToken).ConfigureAwait(false);
        if (!discovered.HasSucceeded(out var containers) || containers is null)
            return discovered.PassUp<DataStoreSchemaImportResult>();

        if (containers.Count == 0)
            SchemaInformationLog<SchemaInformationService>.NothingDiscovered(_logger, connection.Name);

        var merged = DiscoveredSchemaMerge.Merge(store, containers, refresh);

        var discoveredAt = DateTimeOffset.UtcNow;
        store.LastDiscoveredAt = discoveredAt;
        SchemaDiscoveryLog<SchemaInformationService>.LastDiscoveredAtUpdated(_logger, store.Name, discoveredAt);

        SchemaInformationLog<SchemaInformationService>.SchemaMerged(
            _logger, store.Name, merged.ContainersDiscovered, merged.PathsAdded, merged.ContainersAdded, merged.FieldsAdded, merged.FieldsUpdated);
        return DiscoveryWarnings.Carry(merged, discovered.Messages);
    }

    // The one discovery every path runs: the connection's chosen option, checked against its kind,
    // then the kind's own discovery through an open connection.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<IStorageContainer>>> Discover(
        IConnectionImplementationConfiguration connection,
        DataStoreDiscoveryOptions options,
        CancellationToken cancellationToken)
    {
        var chosen = DiscoveryFor(connection);
        if (!chosen.HasSucceeded(out var chosenValue))
            return chosen.PassUp<IReadOnlyList<IStorageContainer>>();

        var (discovery, option) = chosenValue!;

        var live = await _connectionProvider.Get(connection.Name, cancellationToken).ConfigureAwait(false);
        if (live.IsCancelled)
            return live.PassUp<IReadOnlyList<IStorageContainer>>();

        if (!live.HasSucceeded(out var liveValue) || liveValue is null)
        {
            return ConnectionFailures.Caused<IReadOnlyList<IStorageContainer>>(
                live.WithoutValue(),
                live.CurrentMessage is { } buildError
                    ? SchemaInformationLog<SchemaInformationService>.ConnectionBuildFailed(_logger, connection.Name, buildError)
                    : SchemaInformationLog<SchemaInformationService>.ConnectionBuildFailedNoDetails(_logger, connection.Name));
        }

        SchemaInformationLog<SchemaInformationService>.DiscoveryStarting(_logger, connection.Name, connection.Implementation);
        var discovered = await discovery.DiscoverSchema(liveValue, option, options, cancellationToken).ConfigureAwait(false);
        // 2.0 (FDW-7030): a failed or cancelled discovery passes up whole with Caused, keeping its code; only one that found nothing is a new failure.
        if (!discovered.HasSucceeded(out var discoveredValue))
        {
            return discovered.Caused(discovered.CurrentMessage is { } discoveryError ? SchemaInformationLog<SchemaInformationService>.DiscoveryFailed(_logger, connection.Name, discoveryError) : SchemaInformationLog<SchemaInformationService>.DiscoveryFailedNoDetails(_logger, connection.Name)).WithoutValue().PassUp<IReadOnlyList<IStorageContainer>>();
        }

        if (discoveredValue is null)
        {
            return Failure.From(discovered.CurrentMessage is { } discoveryError ? SchemaInformationLog<SchemaInformationService>.DiscoveryFailed(_logger, connection.Name, discoveryError) : SchemaInformationLog<SchemaInformationService>.DiscoveryFailedNoDetails(_logger, connection.Name));
        }

        return discovered;
    }

    // What the connection chose (DiscoveryChoice), and that its kind performs a whole-store discovery. Each refusal says
    // what is missing; none of them is reported as an empty store.
    [ReturnsResultCodes(41011, 61037, 91010)]
    [ReturnsResultCodeRange(61033, 61035)]
    private Result<(ISchemaDiscovery Discovery, ISchemaDiscoveryType Option)> DiscoveryFor(
        IConnectionImplementationConfiguration connection)
    {
        var chosen = DiscoveryChoice.Of(connection, _logger);
        if (!chosen.HasSucceeded(out var chosenValue))
            return chosen.PassUp<(ISchemaDiscovery Discovery, ISchemaDiscoveryType Option)>();

        var (connectionType, option) = chosenValue!;
        if (connectionType is not ISchemaDiscovery discovery)
        {
            return Refuse(SchemaInformationLog<SchemaInformationService>.ConnectionTypeNotDiscoverable(
                _logger, connection.Name, connection.Implementation, option.Name));
        }

        SchemaInformationLog<SchemaInformationService>.DiscoveryOptionResolved(_logger, connection.Name, connection.Implementation, option.Name);
        return Result<(ISchemaDiscovery Discovery, ISchemaDiscoveryType Option)>.Succeeded((discovery, option));
    }

    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(message))]
    private static Result<(ISchemaDiscovery Discovery, ISchemaDiscoveryType Option)> Refuse(IGenericMessage message)
        => Failure.From(message);
}
