using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Dynamic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;
using Fdw.Abstractions;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Caching;
using Fdw.Conventions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Data.DataContainers.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.Logging;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Data.Caching;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Limits;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Results;
using Fdw.Services.Data.Transformations;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Fdw.Services.Data.DataStores;

namespace Fdw.Services.Data.Etl;

/// <summary>
/// Default implementation of the DataGateway service. Routes commands to the appropriate
/// connection based on ConnectionName, enforces per-connection outbound limits before
/// dispatching, and manages container metadata and dataset federation.
/// </summary>
/// <remarks>
/// Limit kinds checked, in order, before a <see cref="DataStoreTarget"/> command dispatches:
///   1. RateLimit (token bucket, in-memory)
///   2. ConcurrencyLimit (SemaphoreSlim per limit of a connection row; a slot is taken without blocking and held
///      until the call finishes, or the cursor is disposed, so a full connection refuses at once)
///   3. MaxResultSize (cap on Paging.Take if command is IQueryCommand)
///   4. QueryTimeout (linked CancellationTokenSource wrapping the caller's)
///   5. DailyBudget (in-memory counter, checked before dispatch, incremented after success)
/// On exceeded: returns GenericResult.Failure with the matching MessageLogging result. Never
/// throws, never blocks (non-blocking semaphore TryEnter).
/// <see cref="OpenRecordSource(IDataCommand, DataStoreTarget, CancellationToken)"/> is held to the same
/// limits (FDW-947): they are checked before the cursor opens, the daily counters advance when it
/// opens, and the concurrency slot and the query timeout stay in force until the caller disposes the
/// cursor. A limit that cannot be resolved refuses the call rather than lifting the limits (FDW-949).
/// </remarks>
[ExcludeFromCodeCoverage]
public sealed partial class EtlDataGateway : IEtlDataGateway, IPushdownPlanningGateway, IHostServiceGateway
{
    private readonly ILogger<EtlDataGateway> _logger;
    private readonly IDataConnectionProvider _connectionProvider;
    private readonly IPlatformConnectionProvider _platformConnections;
    private readonly IDataSetConfigurationProvider _dataSetProvider;
    private readonly IDomainConfigurationProvider<IDataStoreImplementationConfiguration> _dataStoreConfigProvider;
    private readonly IDataStoreProvider? _dataStoreProvider;
    private readonly PredicatePushdownAnalyzer _predicatePushdown;
    private readonly IFrameworkAuthorizationService? _authorizationService;

    private readonly IAuthenticationContextAccessor? _authenticationContextAccessor;
    private readonly ISystemRoleConfiguration? _systemRoles;
    private readonly IConfigurationGatewayProvider? _configurationGateways;

    private readonly IConnectionConfigurationProvider? _connectionConfigProvider;
    private readonly FieldMappingTransformationResolver _fieldTransformations;
    private readonly IGraphDataSetRunner? _graphRunner;
    private readonly FederationSettings? _federation;
    private readonly Fdw.Data.Abstractions.IInMemoryJoinPolicy? _joinPolicy;
    private readonly DataGatewayResultCache? _cache;
    private readonly MainDataGatewayConfiguration? _options;

    private readonly IConnectionLimitResolver _limitResolver;
    private readonly ConnectionLimitCounterStore _counters;

    private readonly ConnectionLimitGates _limitGates = new();

    // Set once, on the copy ForHostServices makes; a gateway that a request's commands reach never has it.
    private bool _servesHostServices;

    /// <summary>
    /// Initializes a new instance of the <see cref="EtlDataGateway"/> class.
    /// </summary>
    /// <param name="loggerFactory">The logger factory for creating loggers.</param>
    /// <param name="connectionProvider">The data connection provider.</param>
    /// <param name="platformConnections">The connections of the platform's own services (FDW-10819).</param>
    /// <param name="dataSetProvider">The dataset configuration provider for federated queries (lazy to break circular DI).</param>
    /// <param name="dataStoreConfigProvider">The DataStore configuration provider (dual-source).</param>
    /// <param name="limitResolver">Resolves the effective outbound limits for a connection.</param>
    /// <param name="counters">Backing store for the daily query counter limits are checked against.</param>
    /// <param name="fieldTransformations">Resolves the transformation chains attached to a data-set source's field mappings (FDW-877).</param>
    /// <param name="authorizationService">Optional authorization service for permission validation.</param>
    /// <param name="dataStoreProvider">On-demand container resolver. When non-null, container commands
    /// resolve the unified container via <c>GetContainer(...)</c>; when null, container routing fails loud.</param>
    /// <param name="cache">Optional process-wide result cache. When null caching is disabled (test paths).</param>
    /// <param name="options">Optional gateway options (EnableCache knob). When null caching is disabled.</param>
    /// <param name="authenticationContextAccessor">
    /// Optional accessor for the calling principal, used to partition cached results by the visibility
    /// scope their session reads under. Read with the same expression the connection uses to select its
    /// session context, so the partition and the session cannot name different principals.
    /// </param>
    /// <param name="connectionConfigProvider">
    /// Optional provider used to name the connection kind behind a target's DataStore. Required whenever
    /// caching is enabled — without it the partition cannot be resolved and the read fails loud.
    /// </param>
    /// <param name="configurationGateways">
    /// The configuration gateways, through which the system context reaches a store the host declared
    /// (<see cref="IDataStore.DeclaredByHost"/>). Without it such a request fails loud; a non-system request over one
    /// is refused either way (FDW-1068).
    /// </param>
    /// <param name="federation">The FDW-level federation settings a Federated data set that states no strategy reads under (FDW-6806).</param>
    /// <param name="graphRunner">
    /// What runs the graph of a Graph data set when one is read (FDW-5291). Without it a read of a Graph data set fails loud with
    /// <c>GraphDataSetRunnerMissing</c>; every other kind of data set is read as before.
    /// </param>
    /// <param name="joinPolicy">How this server's joins in memory match text (FDW-8053); a join in memory run without it is refused.</param>
    /// <param name="systemRoles">The host's system roles, which a path policy that admits platform administrators reads; without them nobody is one (<see cref="ContainerReads"/>).</param>
    public EtlDataGateway(
        ILoggerFactory? loggerFactory,
        IDataConnectionProvider connectionProvider,
        IPlatformConnectionProvider platformConnections,
        IDataSetConfigurationProvider dataSetProvider,
        IDomainConfigurationProvider<IDataStoreImplementationConfiguration> dataStoreConfigProvider,
        IConnectionLimitResolver limitResolver,
        ConnectionLimitCounterStore counters,
        FieldMappingTransformationResolver fieldTransformations,
        IFrameworkAuthorizationService? authorizationService = null,
        IDataStoreProvider? dataStoreProvider = null,
        DataGatewayResultCache? cache = null,
        MainDataGatewayConfiguration? options = null,
        IAuthenticationContextAccessor? authenticationContextAccessor = null,
        IConnectionConfigurationProvider? connectionConfigProvider = null,
        IConfigurationGatewayProvider? configurationGateways = null,
        IGraphDataSetRunner? graphRunner = null,
        FederationSettings? federation = null,
        Fdw.Data.Abstractions.IInMemoryJoinPolicy? joinPolicy = null,
        ISystemRoleConfiguration? systemRoles = null)
    {
        _joinPolicy = joinPolicy;
        _systemRoles = systemRoles;
        _federation = federation;
        var factory = loggerFactory ?? NullLoggerFactory.Instance;
        _logger = factory.CreateLogger<EtlDataGateway>();

        _connectionProvider = connectionProvider;
        _platformConnections = platformConnections;
        _dataSetProvider = dataSetProvider;
        _dataStoreConfigProvider = dataStoreConfigProvider;
        _limitResolver = limitResolver;
        _counters = counters;
        _authorizationService = authorizationService;
        _dataStoreProvider = dataStoreProvider;
        _cache = cache;
        _options = options;
        _authenticationContextAccessor = authenticationContextAccessor;
        _connectionConfigProvider = connectionConfigProvider;
        _configurationGateways = configurationGateways;
        _fieldTransformations = fieldTransformations;
        _graphRunner = graphRunner;

        // Get internal implementation details - these are not injected
        _predicatePushdown = new PredicatePushdownAnalyzer(factory.CreateLogger<PredicatePushdownAnalyzer>());
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A store the host declared (<see cref="IDataStore.DeclaredByHost"/>) follows the rule of
    /// <see cref="Execute{T}(IDataCommand, DataStoreTarget, bool, CancellationToken)"/>: the system context's transaction opens on the
    /// store's configuration gateway, and any other caller is refused before a connection is opened (FDW-10424).
    /// </remarks>
    public async Task<IGenericResult<IDataGatewayTransaction>> BeginTransaction(
        string connectionName,
        CancellationToken cancellationToken = default)
    {
        DataGatewayLogger.TransactionScopeOpened(_logger, connectionName);

        // The connection's name is the data store's name too: the transaction refuses a command for a store of any other name.
        var hostDeclared = await IsHostDeclared(connectionName, cancellationToken).ConfigureAwait(false);
        if (hostDeclared.IsFailure)
            return hostDeclared.ToNewResult<IDataGatewayTransaction>();

        if (hostDeclared.Value)
            return await BeginOnHostStore(connectionName, cancellationToken).ConfigureAwait(false);

        var connectionResult = await (_servesHostServices
            ? _platformConnections.Get(connectionName, cancellationToken)
            : _connectionProvider.Get<IDataConnection>(connectionName, cancellationToken)).ConfigureAwait(false);
        if (!connectionResult.IsSuccess || connectionResult.Value == null)
        {
            return ConnectionFailures.Caused<IDataGatewayTransaction>(
                connectionResult,
                DataGatewayLogger.ConnectionRetrievalFailed(_logger, connectionName, connectionResult.NoValueReason().Message));
        }

        if (connectionResult.Value is not ITransactionalDataConnection transactional)
        {
            return GenericResult<IDataGatewayTransaction>.Failure(
                DataGatewayLogger.TransactionNotSupported(_logger, connectionName));
        }

        var prepared = await UserSessionKeys.Prepare(_authenticationContextAccessor?.Current, cancellationToken).ConfigureAwait(false);
        if (prepared.IsFailure)
            return prepared.ToNewResult<IDataGatewayTransaction>();

        var txnResult = await transactional.BeginTransaction(cancellationToken).ConfigureAwait(false);
        if (!txnResult.IsSuccess || txnResult.Value == null)
        {
            return GenericResult<IDataGatewayTransaction>.Failure(
                DataGatewayLogger.BeginTransactionFailed(_logger, connectionName,
                    txnResult.NoValueReason().Message));
        }

        IDataGatewayTransaction scope = new DataGatewayTransaction(
            txnResult.Value,
            connectionName,
            (command, address, token) => ResolveInUnit(command, address, token),
            _logger);

        return GenericResult<IDataGatewayTransaction>.Success(scope);
    }

    /// <inheritdoc/>
    public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => Execute<T>(command, target, useCache: true, cancellationToken);

    /// <inheritdoc/>
    /// <remarks>
    /// A target in a store the host declared (<see cref="IDataStore.DeclaredByHost"/>) is not run here: a non-system
    /// caller is refused, and the system context is sent to the store's configuration gateway (FDW-1068).
    /// </remarks>
    public async Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.Container, _logger);
        if (outsideUnit.IsFailure) return outsideUnit.ToNewResult<T>();

        var hostDeclared = await IsHostDeclared(target.DataStore, cancellationToken).ConfigureAwait(false);
        if (hostDeclared.IsFailure)
            return hostDeclared.ToNewResult<T>();

        if (hostDeclared.Value)
            return await ExecuteOnHostStore<T>(command, target, useCache, cancellationToken).ConfigureAwait(false);

        return await ExecuteAdmitted(
            command, target.DataStore, ct => ExecuteWithCache<T>(command, target, useCache, ct), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The declared container is resolved and its connection found exactly as for any command; then the connection is handed the container
    /// with its path and/or name replaced (<see cref="ReaddressedContainer"/>). The result cache is not used: its key names the declared
    /// container, not the address read, so a cached page of one file could answer for another (FDW-1952).
    /// </remarks>
    public async Task<IGenericResult<T>> Execute<T>(
        IDataCommand command, DataStoreTarget target, string? pathOverride, string? containerNameOverride, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.Container, _logger);
        if (outsideUnit.IsFailure) return outsideUnit.ToNewResult<T>();

        if (string.IsNullOrWhiteSpace(pathOverride) && string.IsNullOrWhiteSpace(containerNameOverride))
            return await Execute<T>(command, target, cancellationToken).ConfigureAwait(false);

        // A store the host declared is reached through the configuration gateway, which has no address to replace.
        var hostDeclared = await IsHostDeclared(target.DataStore, cancellationToken).ConfigureAwait(false);
        if (hostDeclared.IsFailure)
            return hostDeclared.ToNewResult<T>();

        if (hostDeclared.Value)
            return GenericResult<T>.Failure(EtlDataGatewayLogger.AddressOverrideRefused(_logger, target.DataStore, "the store is declared by the host"));

        return await ExecuteAdmitted(
            command,
            target.DataStore,
            async ct =>
            {
                // The declared container is looked up for its shape; only then are the path and name replaced, just before the read.
                var resolved = await ResolveTargetConnection(command, target, ct).ConfigureAwait(false);
                if (!resolved.IsSuccess)
                    return resolved.ToNewResult<T>();

                var (declared, connection, connectionId) = resolved.Value;
                var container = ReaddressedContainer.TryMake(declared, pathOverride, containerNameOverride);
                if (container is null)
                    return GenericResult<T>.Failure(EtlDataGatewayLogger.AddressOverrideRefused(
                        _logger, target.DataStore, $"the declared container '{declared.Name}' has {(declared.Path is null ? "no path" : $"a path of the kind '{declared.Path.GetType().Name}'")}, which cannot be read at another place"));

                // A policy of the path judges the address that is read, so it is asked again for the one the container is moved to.
                if (ContainerReads.Refusal(command, container, _authenticationContextAccessor?.Current, _systemRoles, _logger) is { } refusal)
                    return GenericResult<T>.Failure(refusal);

                return await RunOnContainer(command, target, connectionId, c => connection.Execute<T>(command, container, c), ct).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
    }

    // Runs one command's work under the limits of the store it targets: a data command and a vectorized one alike, so a
    // connection's limits hold whatever is sent to it.
    private async Task<IGenericResult<T>> ExecuteAdmitted<T>(
        IGenericCommand command, string dataStore, Func<CancellationToken, Task<IGenericResult<T>>> run, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return GenericResult<T>.Failure(ConnectionLimitLog.OperationCancelled(_logger, Guid.Empty));

        var admitted = Admit(dataStore, command, cancellationToken);
        if (!admitted.IsSuccess)
            return admitted.ToNewResult<T>();

        // Held until this call returns: a concurrency slot only limits anything while work occupies it.
        using var lease = admitted.Value!;
        var limits = lease.Limits;
        if (limits.Count == 0)
            return await run(cancellationToken).ConfigureAwait(false);

        var effectiveCt = ApplyQueryTimeout(limits, cancellationToken, out var timeoutCts);

        try
        {
            var result = await run(effectiveCt).ConfigureAwait(false);

            if (result.IsSuccess)
                IncrementDailyCounters(limits);

            return result;
        }
        catch (OperationCanceledException ex) when (timeoutCts?.IsCancellationRequested == true && ex is not null)
        {
            int timeoutSecs = FindQueryTimeoutSeconds(limits)!.Value;
            return GenericResult<T>.Failure(ConnectionLimitLog.QueryTimeoutExceeded(_logger, Guid.Empty, timeoutSecs));
        }
        catch (OperationCanceledException ex) when (ex is not null)
        {
            return GenericResult<T>.Failure(ConnectionLimitLog.OperationCancelled(_logger, Guid.Empty));
        }
        finally
        {
            timeoutCts?.Dispose();
        }
    }

    private async Task<IGenericResult<T>> ExecuteWithCache<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken)
    {
        // Before the partition: what the host adds to the caller's session decides what they may see, so it is part of it.
        var prepared = await UserSessionKeys.Prepare(_authenticationContextAccessor?.Current, cancellationToken).ConfigureAwait(false);
        if (prepared.IsFailure)
            return prepared.ToNewResult<T>();

        bool isQuery = command is IQueryCommand;

        bool cacheEnabled = AnswersFromCache(command);

        string? cacheKey = null;
        var cacheCeiling = TimeSpan.MaxValue;
        if (cacheEnabled)
        {
            var connectionTypeResult = await ResolveConnectionType(target, cancellationToken).ConfigureAwait(false);
            if (!connectionTypeResult.IsSuccess || connectionTypeResult.Value is null)
                return connectionTypeResult.ToNewResult<T>();

            var caller = _authenticationContextAccessor?.Current;
            var partition = connectionTypeResult.Value.CachePartition(caller);
            cacheCeiling = connectionTypeResult.Value.MaxCacheDuration(caller);

            try
            {
                cacheKey = string.Concat(
                    partition, "|", ReaderPartition.Of(caller), "|",
                    CacheKeyBuilder.ComputeCacheKey(command, target), ":", typeof(T).FullName);
            }
            catch (Exception ex)
            {
                return GenericResult<T>.Failure(
                    DataGatewayCacheLog.KeyComputationFailed(_logger, command.CommandType, target.Container, ex.Message));
            }

            if (useCache && _cache!.TryGet<T>(cacheKey, out var cached) && cached is not null)
                return cached;
        }

        // Concurrent misses for one key are one read: the call that leads reads and caches, the others wait
        // for it. A forced refresh (useCache false) reads for itself.
        if (cacheKey is not null && useCache)
        {
            return await _cache!.Coalesce(
                cacheKey,
                () => ReadAndCache<T>(command, target, isQuery, cacheKey, cacheCeiling, cancellationToken),
                cancellationToken).ConfigureAwait(false);
        }

        return await ReadAndCache<T>(command, target, isQuery, cacheKey, cacheCeiling, cancellationToken).ConfigureAwait(false);
    }

    // A claim (FDW-9487) holds the rows it reads for its unit of work, so it is read every time and never answered from the cache.
    private bool AnswersFromCache(IDataCommand command)
        => CacheEnabled && command is IQueryCommand { ClaimsRows: false } && CachePolicy.IsEnabled(command);

    private async Task<IGenericResult<T>> ReadAndCache<T>(
        IDataCommand command,
        DataStoreTarget target,
        bool isQuery,
        string? cacheKey,
        TimeSpan cacheCeiling,
        CancellationToken cancellationToken)
    {
        // The clock before a read that will be cached: a write that lands while it runs keeps its result out of the
        // cache (FDW-4782).
        long? readFrom = cacheKey is null ? null : _cache!.Now();
        var result = await ExecuteCore<T>(command, target, cancellationToken).ConfigureAwait(false);

        ApplyCacheOutcome(command, target, result, isQuery, cacheKey, cacheCeiling, readFrom);
        return result;
    }



    /// <inheritdoc/>
    public void InvalidateCachedResults(DataStoreTarget target)
    {
        if (!CacheEnabled)
            return;

        _cache!.InvalidateByTag(CacheKeyBuilder.TagFor(target));
    }

    private bool CacheEnabled => _cache is not null && _options is not null && _options.EnableCache;

    private void ApplyCacheOutcome<T>(
        IDataCommand command,
        DataStoreTarget target,
        IGenericResult<T> result,
        bool isQuery,
        string? cacheKey,
        TimeSpan cacheCeiling,
        long? readFrom)
    {
        if (!CacheEnabled || !result.IsSuccess)
            return;

        if (isQuery)
        {
            if (cacheKey is not null && readFrom is { } from)
            {
                _ = _cache!.Set(
                    cacheKey,
                    result,
                    CacheKeyBuilder.GetInvalidationTags(command, target),
                    CachePolicy.GetDuration(command, cacheCeiling),
                    from);
            }

            return;
        }

        _cache!.InvalidateByTags(CacheKeyBuilder.GetInvalidationTags(command, target));
    }

    private async Task<IGenericResult<T>> ExecuteCore<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken)
    {
        var resolved = await ResolveTargetConnection(command, target, cancellationToken).ConfigureAwait(false);
        if (!resolved.IsSuccess)
            return resolved.ToNewResult<T>();

        var (dataContainer, connection, connectionId) = resolved.Value;
        return await RunOnContainer(command, target, connectionId, ct => connection.Execute<T>(command, dataContainer, ct), cancellationToken).ConfigureAwait(false);
    }

    // The container a target names and the connection its store reaches it by: what every command run on a store needs
    // before it runs, a data command and a vectorized one alike.
    private async Task<IGenericResult<(IDataContainer Container, IDataConnection Connection, Guid ConnectionId)>> ResolveTargetConnection(
        IGenericCommand command, DataStoreTarget target, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(target.DataStore))
            return GenericResult<(IDataContainer, IDataConnection, Guid)>.Failure(DataServiceResultCodes.ByName("DataStoreNameRequired"), _logger);

        DataGatewayLogger.ExecuteContainerEntering(_logger, target.DataStore, target.Path, target.Container);

        var containerResult = await ResolveContainerResult(target, ContainersJoined.By(command, target.Container), cancellationToken).ConfigureAwait(false);
        if (!containerResult.IsSuccess)
            return containerResult.ToNewResult<(IDataContainer, IDataConnection, Guid)>();

        var dataContainer = containerResult.Value;
        if (dataContainer is null)
            return GenericResult<(IDataContainer, IDataConnection, Guid)>.Failure(DataGatewayLogger.ContainerNotFound(_logger, target.Container));

        if (ContainerReads.Refusal(command, dataContainer, _authenticationContextAccessor?.Current, _systemRoles, _logger) is { } readRefusal)
            return GenericResult<(IDataContainer, IDataConnection, Guid)>.Failure(readRefusal);

        if (PrivilegedReads.Refusal(command, target.Container, dataContainer.Schema, _authenticationContextAccessor?.Current, _options?.PrivilegedReadPermission, _logger) is { } privilegedRefusal)
            return GenericResult<(IDataContainer, IDataConnection, Guid)>.Failure(privilegedRefusal);

        var connectionResult = await ResolveStoreConnection(target.DataStore, cancellationToken).ConfigureAwait(false);
        if (!connectionResult.IsSuccess || connectionResult.Value.Connection is null)
            return connectionResult.ToNewResult<(IDataContainer, IDataConnection, Guid)>();

        return GenericResult<(IDataContainer, IDataConnection, Guid)>.Success(
            (dataContainer, connectionResult.Value.Connection, connectionResult.Value.ConnectionId));
    }

    // The connection a data store reaches its data by: what a command needs whether or not it names a container, a scripted
    // command naming none.
    private async Task<IGenericResult<(Guid ConnectionId, IDataConnection Connection)>> ResolveStoreConnection(string dataStore, CancellationToken cancellationToken)
    {
        // The store's row alone: ConnectionId is a field of it. Reading it whole composed every path,
        // container, field and key under it, a query per collection per row, on every command (FDW-970).
        // A failed read is passed up with its own code; only a store that is not there answers DataStoreNotFoundForSource (FDW-8952).
        var storeResult = (await _dataStoreConfigProvider.Get(dataStore, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => GenericResult<IDataStoreImplementationConfiguration>.Failure(DataGatewayLogger.DataStoreNotFoundForSource(_logger, dataStore)));
        if (storeResult.IsFailure)
        {
            return storeResult.ToNewResult<(Guid, IDataConnection)>();
        }

        // An abstract store (FDW-8723) has no connection, so every command on it is refused here by name, before a connection is looked up.
        var store = storeResult.Value!;
        var connectionId = DataStoreConnection.Of(dataStore, store.ConnectionId, store.Implementation, _logger);
        if (connectionId.IsFailure)
            return connectionId.ToNewResult<(Guid, IDataConnection)>();

        // The store the platform keeps its own rows in is open to the platform's services alone (FDW-10819). A data set's sources never come here: they take
        // their connections from the general provider, whoever reads the data set.
        var connectionResult = await (_servesHostServices
            ? _platformConnections.Get(connectionId.Value, cancellationToken)
            : _connectionProvider.Get(connectionId.Value, cancellationToken)).ConfigureAwait(false);
        if (!connectionResult.IsSuccess || connectionResult.Value == null)
        {
            var reason = connectionResult.NoValueReason().Message;
            // The connection provider refused or could not give this connection, so it raised the failure (FDW-4279).
            return ConnectionFailures.RaisedBy<(Guid, IDataConnection)>(
                ConnectionFailures.Caused<IDataConnection>(
                    connectionResult,
                    DataGatewayLogger.DataStoreConnectionNotResolved(_logger, dataStore, connectionId.Value.ToString(), reason)),
                connectionId.Value);
        }

        return GenericResult<(Guid, IDataConnection)>.Success((connectionId.Value, connectionResult.Value));
    }

    // Runs one command's work on the container, timed and logged the same for every command.
    private async Task<IGenericResult<T>> RunOnContainer<T>(
        IGenericCommand command, DataStoreTarget target, Guid connectionId, Func<CancellationToken, Task<IGenericResult<T>>> run, CancellationToken cancellationToken)
    {
        DataGatewayLogger.ExecutingContainerCommand(_logger, command.GetType().Name, target.Container, target.DataStore);

        var stopwatch = Stopwatch.StartNew();
        var result = await run(cancellationToken).ConfigureAwait(false);
        stopwatch.Stop();

        if (result.IsSuccess)
            DataGatewayLogger.ContainerCommandCompleted(_logger, target.Container, stopwatch.Elapsed.TotalMilliseconds);
        else
            DataGatewayLogger.ContainerCommandFailed(_logger, target.Container, result.FailureReason().Message);

        // A failure the connection returned names the connection that raised it, so a run that stops on it can say which connection it came from (FDW-4279).
        return result.IsSuccess ? result : ConnectionFailures.RaisedBy<T>(result, connectionId);
    }

    private async Task<IGenericResult<IConnectionType>> ResolveConnectionType(
        DataStoreTarget target,
        CancellationToken cancellationToken)
    {
        if (_connectionConfigProvider is null)
        {
            return GenericResult<IConnectionType>.Failure(
                DataGatewayCacheLog.CachePartitionUnavailable(
                    _logger, target.DataStore, "no connection configuration provider is registered"));
        }

        // Both rows alone: the partition needs the store's ConnectionId and the connection's
        // Implementation, and this runs before every cached command's cache is even checked (FDW-970).
        // A failed read is passed up with its own code; only a store that is not there answers CachePartitionUnavailable (FDW-8952).
        var storeResult = (await _dataStoreConfigProvider.Get(target.DataStore, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => GenericResult<IDataStoreImplementationConfiguration>.Failure(
                DataGatewayCacheLog.CachePartitionUnavailable(_logger, target.DataStore, "the DataStore could not be resolved")));
        if (storeResult.IsFailure)
        {
            return storeResult.ToNewResult<IConnectionType>();
        }

        var storeFound = storeResult.Value!;

        // Before any cache is read: an abstract store (FDW-8723) is refused by name, not as a partition that could not be found.
        var connectionId = DataStoreConnection.Of(target.DataStore, storeFound.ConnectionId, storeFound.Implementation, _logger);
        if (connectionId.IsFailure)
            return connectionId.ToNewResult<IConnectionType>();

        var connectionResult = (await _connectionConfigProvider
            .Get(connectionId.Value, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => GenericResult<IConnectionImplementationConfiguration>.Failure(
                DataGatewayCacheLog.CachePartitionUnavailable(_logger, target.DataStore, "the DataStore's connection configuration could not be resolved")));
        if (connectionResult.IsFailure)
        {
            return connectionResult.ToNewResult<IConnectionType>();
        }

        var connectionFound = connectionResult.Value!;

        if (string.IsNullOrWhiteSpace(connectionFound.Implementation))
        {
            return GenericResult<IConnectionType>.Failure(
                DataGatewayCacheLog.CachePartitionUnavailable(
                    _logger, target.DataStore, "the connection declares no Implementation"));
        }

        if (ReferenceEquals(ConnectionTypes.ByName(connectionFound.Implementation), ConnectionTypes.NotFound))
        {
            return GenericResult<IConnectionType>.Failure(
                DataGatewayCacheLog.CachePartitionUnavailable(
                    _logger,
                    target.DataStore,
                    $"connection type '{connectionFound.Implementation}' is not registered"));
        }

        return GenericResult<IConnectionType>.Success(
            ConnectionTypes.ByName(connectionFound.Implementation));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The container and its connection are resolved as for any command; a store the host declares is read through the configuration gateway,
    /// so it is not offered (<c>PushdownNotOffered</c>) and a planner reads it in memory as before.
    /// </remarks>
    public async Task<IGenericResult<PushdownContainer>> Describe(DataStoreTarget target, CancellationToken cancellationToken = default)
    {
        var hostDeclared = await IsHostDeclared(target.DataStore, cancellationToken).ConfigureAwait(false);
        if (hostDeclared.IsFailure)
            return hostDeclared.ToNewResult<PushdownContainer>();

        if (hostDeclared.Value)
            return GenericResult<PushdownContainer>.Failure(
                DataServiceResultCodes.ByName("PushdownNotOffered"), _logger,
                ResultDetails.Create("container", target.Container, "dataStore", target.DataStore, "reason", "the host declares this store and reads it through the configuration gateway"));

        var resolved = await ResolveTargetConnection(new QueryCommand<Dictionary<string, object?>>(), target, cancellationToken).ConfigureAwait(false);
        if (!resolved.IsSuccess)
            return resolved.ToNewResult<PushdownContainer>();

        // A failed read is passed up with its own code; only a store that is not there answers DataStoreNotFoundForSource (FDW-8952).
        var store = (await _dataStoreConfigProvider.Get(target.DataStore, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => GenericResult<IDataStoreImplementationConfiguration>.Failure(DataGatewayLogger.DataStoreNotFoundForSource(_logger, target.DataStore)));
        return store.IsFailure
            ? store.ToNewResult<PushdownContainer>()
            : GenericResult<PushdownContainer>.Success(PushdownContainers.Of(store.Value!.Id, resolved.Value.Container, resolved.Value.Connection));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IRecordSource<DataRecord>>> OpenRecordSource(
        IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.Container, _logger);
        if (outsideUnit.IsFailure) return outsideUnit.ToNewResult<IRecordSource<DataRecord>>();

        if (cancellationToken.IsCancellationRequested)
            return GenericResult<IRecordSource<DataRecord>>.Failure(ConnectionLimitLog.OperationCancelled(_logger, Guid.Empty));

        var hostDeclared = await IsHostDeclared(target.DataStore, cancellationToken).ConfigureAwait(false);
        if (hostDeclared.IsFailure)
            return hostDeclared.ToNewResult<IRecordSource<DataRecord>>();

        if (hostDeclared.Value)
            return await OpenOnHostStore(command, target, cancellationToken).ConfigureAwait(false);

        var admitted = Admit(target.DataStore, command, cancellationToken);
        if (!admitted.IsSuccess)
            return admitted.ToNewResult<IRecordSource<DataRecord>>();

        return await OpenWithinLimits(admitted.Value!, command, target, null, null, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The declared container is resolved and its connection found exactly as for any open; then the read goes to the container with its
    /// path and/or name replaced (<see cref="ReaddressedContainer"/>), which keeps the declared fields and keys. A store the host declared
    /// is refused, as the Execute override refuses it: it is reached through its configuration gateway, which has no address to replace.
    /// </remarks>
    public async Task<IGenericResult<IRecordSource<DataRecord>>> OpenRecordSource(
        IDataCommand command, DataStoreTarget target, string? pathOverride, string? containerNameOverride, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.Container, _logger);
        if (outsideUnit.IsFailure) return outsideUnit.ToNewResult<IRecordSource<DataRecord>>();

        if (string.IsNullOrWhiteSpace(pathOverride) && string.IsNullOrWhiteSpace(containerNameOverride))
            return await OpenRecordSource(command, target, cancellationToken).ConfigureAwait(false);

        if (cancellationToken.IsCancellationRequested)
            return GenericResult<IRecordSource<DataRecord>>.Failure(ConnectionLimitLog.OperationCancelled(_logger, Guid.Empty));

        var hostDeclared = await IsHostDeclared(target.DataStore, cancellationToken).ConfigureAwait(false);
        if (hostDeclared.IsFailure)
            return hostDeclared.ToNewResult<IRecordSource<DataRecord>>();

        if (hostDeclared.Value)
            return GenericResult<IRecordSource<DataRecord>>.Failure(
                EtlDataGatewayLogger.AddressOverrideRefused(_logger, target.DataStore, "the store is declared by the host"));

        var admitted = Admit(target.DataStore, command, cancellationToken);
        if (!admitted.IsSuccess)
            return admitted.ToNewResult<IRecordSource<DataRecord>>();

        return await OpenWithinLimits(admitted.Value!, command, target, pathOverride, containerNameOverride, cancellationToken).ConfigureAwait(false);
    }

    // What the limits hold has to outlive this call: the connection returns once the cursor is open and
    // the rows are read afterwards. So on success the lease (concurrency slots) and the timeout source are
    // handed to the returned source, which keeps them until the caller disposes the cursor; on any other
    // exit they are released here. A connection with nothing to keep enforcing gets its cursor back as is.
    private async Task<IGenericResult<IRecordSource<DataRecord>>> OpenWithinLimits(
        ConnectionLimitLease lease,
        IDataCommand command,
        DataStoreTarget target,
        string? pathOverride,
        string? containerNameOverride,
        CancellationToken cancellationToken)
    {
        var limits = lease.Limits;
        var timeoutSeconds = FindQueryTimeoutSeconds(limits);
        var effectiveCt = ApplyQueryTimeout(limits, cancellationToken, out var timeoutCts);
        var handedOver = false;

        try
        {
            var opened = await OpenRecordSourceCore(command, target, pathOverride, containerNameOverride, effectiveCt).ConfigureAwait(false);
            if (!opened.IsSuccess)
                return opened;

            IncrementDailyCounters(limits);

            if (timeoutCts is null && !lease.HoldsSlots)
                return opened;

            handedOver = true;
            return GenericResult<IRecordSource<DataRecord>>.Success(
                new LimitedRecordSource(opened.Value!, lease, timeoutCts, timeoutSeconds.GetValueOrDefault(), _logger));
        }
        catch (OperationCanceledException ex) when (timeoutCts?.IsCancellationRequested == true && ex is not null)
        {
            return GenericResult<IRecordSource<DataRecord>>.Failure(
                ConnectionLimitLog.QueryTimeoutExceeded(_logger, Guid.Empty, timeoutSeconds.GetValueOrDefault()));
        }
        catch (OperationCanceledException ex) when (ex is not null)
        {
            return GenericResult<IRecordSource<DataRecord>>.Failure(
                ConnectionLimitLog.OperationCancelled(_logger, Guid.Empty));
        }
        finally
        {
            if (!handedOver)
            {
                timeoutCts?.Dispose();
                lease.Dispose();
            }
        }
    }

    // The container and its connection, resolved as for any command; then StableRead chooses how the rows are read (a cursor, keyset pages,
    // or a refusal), the same choice every gateway makes. A keyset page runs on the connection as any command does, never through the cache.
    private async Task<IGenericResult<IRecordSource<DataRecord>>> OpenRecordSourceCore(
        IDataCommand command, DataStoreTarget target, string? pathOverride, string? containerNameOverride, CancellationToken cancellationToken)
    {
        DataGatewayLogger.OpeningRecordSource(_logger, target.DataStore, target.Container);

        var resolved = await ResolveTargetConnection(command, target, cancellationToken).ConfigureAwait(false);
        if (!resolved.IsSuccess)
            return resolved.ToNewResult<IRecordSource<DataRecord>>();

        var (declared, connection, connectionId) = resolved.Value;
        IDataContainer container = declared;
        if (!string.IsNullOrWhiteSpace(pathOverride) || !string.IsNullOrWhiteSpace(containerNameOverride))
        {
            if (ReaddressedContainer.TryMake(declared, pathOverride, containerNameOverride) is not { } readdressed)
                return GenericResult<IRecordSource<DataRecord>>.Failure(EtlDataGatewayLogger.AddressOverrideRefused(
                    _logger, target.DataStore, $"the declared container '{declared.Name}' has {(declared.Path is null ? "no path" : $"a path of the kind '{declared.Path.GetType().Name}'")}, which cannot be read at another place"));

            // A policy of the path judges the address that is read, so it is asked again for the one the container is moved to.
            if (ContainerReads.Refusal(command, readdressed, _authenticationContextAccessor?.Current, _systemRoles, _logger) is { } refusal)
                return GenericResult<IRecordSource<DataRecord>>.Failure(refusal);

            container = readdressed;
        }

        var result = await StableRead.OpenContainer(
            command,
            container,
            connection,
            (page, ct) => RunOnContainer(page, target, connectionId, c => connection.Execute<IEnumerable<Dictionary<string, object?>>>(page, container, c), ct),
            $"container '{container.Name}' of data store '{target.DataStore}'",
            _logger,
            cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
            DataGatewayLogger.RecordSourceOpened(_logger, target.DataStore, target.Container);

        return result;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.DataSet, _logger);
        if (outsideUnit.IsFailure) return outsideUnit.ToNewResult<T>();

        var resolved = await ResolveDataSet(target, cancellationToken).ConfigureAwait(false);
        if (!resolved.IsSuccess)
            return resolved.ToNewResult<T>();

        var (strategy, context) = resolved.Value;
        return await strategy.Execute<T>(context, command, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IRecordSource<DataRecord>>> OpenRecordSource(
        IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.DataSet, _logger);
        if (outsideUnit.IsFailure) return outsideUnit.ToNewResult<IRecordSource<DataRecord>>();

        var resolved = await ResolveDataSet(target, cancellationToken).ConfigureAwait(false);
        if (!resolved.IsSuccess)
            return resolved.ToNewResult<IRecordSource<DataRecord>>();

        var (strategy, context) = resolved.Value;
        return await StableRead.OpenDataSet(command, strategy, context, _logger, cancellationToken).ConfigureAwait(false);
    }

    // The data set, admitted, and the kind that runs it: what every command on a data set needs before it runs.
    private async Task<IGenericResult<(IDataSetType Strategy, DataSetExecutionContext Context)>> ResolveDataSet(
        DataSetTarget target, CancellationToken cancellationToken)
    {
        var cfgResult = await _dataSetProvider.Get(target.DataSet, cancellationToken).ConfigureAwait(false);
        if (!cfgResult.IsSuccess)
            return cfgResult.ToNewResult<(IDataSetType, DataSetExecutionContext)>();
        if (cfgResult.Value is null)
            return GenericResult<(IDataSetType, DataSetExecutionContext)>.Failure(
                DataGatewayLogger.DataSetNotFound(_logger, target.DataSet, DataGatewayLogger.DataSetNotVisibleReason));

        var config = cfgResult.Value;

        if (_dataStoreProvider is null)
            return GenericResult<(IDataSetType, DataSetExecutionContext)>.Failure(
                DataGatewayLogger.DataSetNotFound(_logger, target.DataSet, "IDataStoreProvider is not available; cannot execute a DataSet"));

        var sourcesAdmitted = await AdmitSources(config, cancellationToken).ConfigureAwait(false);
        if (sourcesAdmitted.IsFailure)
            return sourcesAdmitted.ToNewResult<(IDataSetType, DataSetExecutionContext)>();

        if (string.IsNullOrWhiteSpace(config.Implementation))
            return GenericResult<(IDataSetType, DataSetExecutionContext)>.Failure(
                DataGatewayLogger.DataSetNotFound(_logger, target.DataSet, "DataSet configuration has no Implementation (strategy kind)"));

        var strategy = DataSetTypes.ByName(config.Implementation);
        if (ReferenceEquals(strategy, DataSetTypes.NotFound))
            return GenericResult<(IDataSetType, DataSetExecutionContext)>.Failure(
                DataGatewayLogger.DataSetNotFound(_logger, target.DataSet, $"DataSet strategy type '{config.Implementation}' is not a registered DataSetTypes member"));

        DataGatewayLogger.RoutingToDataSet(_logger, target.DataSet);
        return GenericResult<(IDataSetType, DataSetExecutionContext)>.Success(
            (strategy, new DataSetExecutionContext(config, _connectionProvider, _dataStoreProvider, _predicatePushdown, _fieldTransformations, _logger, this, _graphRunner, _federation, _joinPolicy)));
    }



    // ============================================================
    // Host-declared stores (FDW-1068)
    // ============================================================

    // Whether the store a target names is one the host declared in configurationSchema.json. Read off the store
    // itself (IDataStore.DeclaredByHost), which the configuration gateway that built it set; never off its name. A
    // name that resolves to no store is not a host store: the read goes on and fails where it always did. A lookup that broke says nothing about
    // the store, so it is a failure and the command is refused, never read as "not the host's", which would let a caller past the protection of a
    // host store whose flag could not be read (FDW-4281 fixed this in the ETL gateway; FDW-3630).
    private async Task<IGenericResult<bool>> IsHostDeclared(string? dataStoreName, CancellationToken cancellationToken)
    {
        if (_dataStoreProvider is null || string.IsNullOrWhiteSpace(dataStoreName))
            return GenericResult<bool>.Success(false);

        // The store's row and not its tree (FDW-4253): this runs for every command, and building a 500-container store to read one flag was the
        // first thing a command waited for.
        var store = await _dataStoreProvider.GetReference(dataStoreName, cancellationToken).ConfigureAwait(false);
        if (store is { IsFailure: true })
            return FailureCategory.IsMissing(store) ? GenericResult<bool>.Success(false) : store.ToNewResult<bool>();

        return GenericResult<bool>.Success(store is { Value.DeclaredByHost: true });
    }

    /// <inheritdoc/>
    public IDataGateway ForHostServices()
    {
        var serving = (EtlDataGateway)MemberwiseClone();
        serving._servesHostServices = true;
        return serving;
    }

    // A host store is the platform's own: a request is refused, and the system context reads it through the
    // configuration gateway onto it, which is the one path built for those stores. The host declares each such store
    // beside the connection of the same name that serves it, so that is the gateway asked for; a host that declares
    // none of that name gets the provider's refusal naming the ones it does declare. One of the host's own services
    // (ForHostServices) goes the same way as its caller, whose session the store's connection carries (FDW-10431).
    private IGenericResult<IConfigurationGateway> HostStoreGateway(string dataStoreName, string container)
    {
        if (_authenticationContextAccessor?.Current is not { IsSystemContext: true })
        {
            if (!_servesHostServices)
            {
                return GenericResult<IConfigurationGateway>.Failure(
                    DataServiceResultCodes.ByName("HostDeclaredStoreRefused"), _logger,
                    ResultDetails.Create("dataStore", dataStoreName, "container", container));
            }

            DataGatewayLogger.HostServiceReachesDeclaredStore(_logger, dataStoreName, container);
        }

        if (_configurationGateways is null)
        {
            return GenericResult<IConfigurationGateway>.Failure(
                DataServiceResultCodes.ByName("NoConfigurationGateway"), _logger,
                ResultDetails.Create("ConnectionName", dataStoreName, "Registered", "no configuration gateway provider was given to this data gateway"));
        }

        return _configurationGateways.Get(dataStoreName);
    }

    // A configuration gateway keeps every read; this gateway keeps only those whose command asks for it. The command's choice holds here too, so a
    // queue, a claim or a run's events on a declared store is read fresh, as on a stored one (FDW-10424).
    private async Task<IGenericResult<T>> ExecuteOnHostStore<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken)
    {
        var gateway = HostStoreGateway(target.DataStore, target.Container);
        if (gateway.IsFailure)
            return gateway.ToNewResult<T>();

        return await gateway.Value!.Execute<T>(command, target, useCache && CachePolicy.IsEnabled(command), cancellationToken).ConfigureAwait(false);
    }

    private async Task<IGenericResult<IDataGatewayTransaction>> BeginOnHostStore(string dataStoreName, CancellationToken cancellationToken)
    {
        var gateway = HostStoreGateway(dataStoreName, string.Empty);
        if (gateway.IsFailure)
            return gateway.ToNewResult<IDataGatewayTransaction>();

        return await gateway.Value!.BeginTransaction(dataStoreName, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IGenericResult<IRecordSource<DataRecord>>> OpenOnHostStore(
        IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken)
    {
        var gateway = HostStoreGateway(target.DataStore, target.Container);
        if (gateway.IsFailure)
            return gateway.ToNewResult<IRecordSource<DataRecord>>();

        return await gateway.Value!.OpenRecordSource(command, target, cancellationToken).ConfigureAwait(false);
    }

    // A data set over a host store would hand its rows to whoever may read the data set, so a non-system caller is
    // refused when any source sits in one. The system context runs the data set as it always has.
    private async Task<IGenericResult> AdmitSources(IDataSetImplementationConfiguration config, CancellationToken cancellationToken)
    {
        if (_authenticationContextAccessor?.Current is { IsSystemContext: true })
            return GenericResult.Success();

        foreach (var source in config.Sources)
        {
            var hostDeclared = await IsHostDeclared(source.DataStoreName, cancellationToken).ConfigureAwait(false);
            if (hostDeclared.IsFailure)
                return hostDeclared;

            if (hostDeclared.Value)
            {
                return GenericResult.Failure(
                    DataServiceResultCodes.ByName("HostDeclaredStoreRefused"), _logger,
                    ResultDetails.Create("dataStore", source.DataStoreName, "container", source.ContainerName));
            }
        }

        return GenericResult.Success();
    }

    // The container a command of a unit of work names, after the same check of who may read it as a command outside one gets.
    private async Task<IGenericResult<IDataContainer>> ResolveInUnit(IDataCommand command, DataStoreTarget target, CancellationToken ct)
    {
        var resolved = await ResolveContainerResult(target, ContainersJoined.By(command, target.Container), ct).ConfigureAwait(false);
        return resolved is { IsSuccess: true, Value: { } container }
            && ContainerReads.Refusal(command, container, _authenticationContextAccessor?.Current, _systemRoles, _logger) is { } refusal
                ? GenericResult<IDataContainer>.Failure(refusal)
                : resolved;
    }

    private async Task<IGenericResult<IDataContainer>> ResolveContainerResult(DataStoreTarget target, IReadOnlyCollection<string> joined, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(target.Container))
            return GenericResult<IDataContainer>.Failure(DataGatewayLogger.ContainerNotFound(_logger, target.Container));

        if (string.IsNullOrWhiteSpace(target.DataStore))
            return GenericResult<IDataContainer>.Failure(DataServiceResultCodes.ByName("DataStoreNameRequired"), _logger);

        if (_dataStoreProvider is null)
            return GenericResult<IDataContainer>.Failure(DataGatewayLogger.DataStoreProviderUnavailable(_logger));

        // A command that joins names more containers than its own, and the translator finds a join target among the containers of the store this one
        // came from (FDW-4328); a command that joins nothing asks for its container alone.
        var containerResult = await (joined.Count == 0
                ? _dataStoreProvider.Get(target.DataStore, target.Path ?? string.Empty, target.Container, ct)
                : _dataStoreProvider.Get(target.DataStore, target.Path ?? string.Empty, target.Container, joined, ct))
            .ConfigureAwait(false);

        if (!containerResult.IsSuccess)
            return containerResult.ToNewResult<IDataContainer>();
        if (containerResult.Value is null)
            return GenericResult<IDataContainer>.Failure(DataGatewayLogger.ContainerNotFound(_logger, target.Container));

        return GenericResult<IDataContainer>.Success(containerResult.Value);
    }

    // The limit gate every DataStoreTarget read goes through -- Execute and OpenRecordSource both admit
    // here, so a streamed read is held to exactly the limits a buffered one is (FDW-947). On success the
    // lease carries the limits that applied and any concurrency slots taken, and the caller disposes it
    // when the work is finished. A limit that cannot be read is a refusal, not "no limit" (FDW-949); an
    // empty list is the normal state of a connection nobody has limited.
    private IGenericResult<ConnectionLimitLease> Admit(string connectionName, IGenericCommand command, CancellationToken cancellationToken)
    {
        var limitsResult = _limitResolver.Resolve(connectionName, cancellationToken);
        if (!limitsResult.IsSuccess)
        {
            return GenericResult<ConnectionLimitLease>.Failure(
                ConnectionLimitLog.LimitResolutionFailed(_logger, Guid.Empty, limitsResult.FailureReason().Message));
        }

        var lease = new ConnectionLimitLease(limitsResult.Value!);
        if (lease.Limits.Count == 0)
        {
            ConnectionLimitLog.NoLimitsConfigured(_logger, Guid.Empty);
            return GenericResult<ConnectionLimitLease>.Success(lease);
        }

        foreach (var limit in lease.Limits)
        {
            var refusal = CheckLimit<ConnectionLimitLease>(limit, command, lease);
            if (refusal is not null)
            {
                // Slots taken by an earlier limit, or an earlier check of this one, go back.
                lease.Dispose();
                return refusal;
            }
        }

        return GenericResult<ConnectionLimitLease>.Success(lease);
    }

    private IGenericResult<T>? CheckLimit<T>(
        ConnectionLimitConfiguration limit,
        IGenericCommand command,
        ConnectionLimitLease lease)
    {
        var baseCfg = limit;

        if (baseCfg.EnforceMaxPerSecond.HasValue)
        {
            var rateResult = CheckRateLimit<T>(baseCfg);
            if (rateResult is not null)
                return rateResult;
        }

        if (baseCfg.EnforceMaxConcurrent.HasValue)
        {
            var concurrencyResult = CheckConcurrency<T>(baseCfg, lease);
            if (concurrencyResult is not null)
                return concurrencyResult;
        }

        if (baseCfg.EnforceMaxRows.HasValue)
        {
            var sizeResult = CheckMaxResultSize<T>(baseCfg, command);
            if (sizeResult is not null)
                return sizeResult;
        }

        if (baseCfg.EnforceMaxQueriesPerDay.HasValue)
        {
            var budgetResult = CheckDailyBudget<T>(baseCfg);
            if (budgetResult is not null)
                return budgetResult;
        }

        return null;
    }

    // A bucket whose burst is not stated holds one second of its rate: that is what the rate means, not a stand-in for a missing value.
    private static double BurstSize(ConnectionLimitConfiguration limit, int maxPerSecond)
    {
        if (limit.EnforceBurstSize is { } stated)
            return stated;

        return maxPerSecond;
    }

    private IGenericResult<T>? CheckRateLimit<T>(ConnectionLimitConfiguration limit)
    {
        int maxPerSecond = limit.EnforceMaxPerSecond!.Value;
        double burst = BurstSize(limit, maxPerSecond);
        if (_limitGates.TryTake(limit, maxPerSecond, burst, out var tokensLeft))
            return null;

        double rate = maxPerSecond - tokensLeft;
        return GenericResult<T>.Failure(
            ConnectionLimitLog.RateExceeded(_logger, limit.ConnectionConfigurationId, rate, maxPerSecond));
    }

    // Takes a slot and leaves it taken: the lease hands it back when the call finishes or the cursor is
    // disposed. This used to Wait(0) and Release() straight away, which never held a slot and so could
    // never refuse anything (FDW-949).
    private IGenericResult<T>? CheckConcurrency<T>(ConnectionLimitConfiguration limit, ConnectionLimitLease lease)
    {
        int maxConcurrent = limit.EnforceMaxConcurrent!.Value;
        var semaphore = _limitGates.Gate(limit, maxConcurrent);

        if (!semaphore.Wait(0))
        {
            return GenericResult<T>.Failure(
                ConnectionLimitLog.ConcurrencyBlocked(
                    _logger,
                    limit.ConnectionConfigurationId,
                    maxConcurrent - semaphore.CurrentCount,
                    maxConcurrent));
        }

        lease.Hold(semaphore);
        return null;
    }

    private IGenericResult<T>? CheckMaxResultSize<T>(ConnectionLimitConfiguration limit, IGenericCommand command)
    {
        int maxRows = limit.EnforceMaxRows!.Value;

        // A nearest search asks for its rows by count, as a page does.
        if (command is INearestCommand nearest && nearest.Take > maxRows)
        {
            return GenericResult<T>.Failure(
                ConnectionLimitLog.MaxResultSizeExceeded(_logger, limit.ConnectionConfigurationId, nearest.Take, maxRows));
        }

        if (command is IQueryCommand qc && qc.Paging is not null)
        {
            if (qc.Paging.Take is { } requested && requested > maxRows)
                return GenericResult<T>.Failure(
                    ConnectionLimitLog.MaxResultSizeExceeded(
                        _logger,
                        limit.ConnectionConfigurationId,
                        requested,
                        maxRows));
        }

        return null;
    }

    private IGenericResult<T>? CheckDailyBudget<T>(ConnectionLimitConfiguration limit)
    {
        var queries = _counters.ReadQueryCount(limit.ConnectionConfigurationId);

        if (limit.EnforceMaxQueriesPerDay.HasValue && queries >= limit.EnforceMaxQueriesPerDay.Value)
            return GenericResult<T>.Failure(
                ConnectionLimitLog.DailyQueryBudgetExhausted(
                    _logger,
                    limit.ConnectionConfigurationId,
                    queries,
                    limit.EnforceMaxQueriesPerDay.Value));

        return null;
    }

    private static CancellationToken ApplyQueryTimeout(
        IReadOnlyList<ConnectionLimitConfiguration> limits,
        CancellationToken callerCt,
        out CancellationTokenSource? timeoutCts)
    {
        int? timeoutSeconds = FindQueryTimeoutSeconds(limits);
        if (timeoutSeconds is null)
        {
            timeoutCts = null;
            return callerCt;
        }

        timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds.Value));
        return CancellationTokenSource.CreateLinkedTokenSource(callerCt, timeoutCts.Token).Token;
    }

    private static int? FindQueryTimeoutSeconds(IReadOnlyList<ConnectionLimitConfiguration> limits)
    {
        foreach (var limit in limits)
        {
            if (limit.EnforceTimeoutSeconds.HasValue)
                return limit.EnforceTimeoutSeconds.Value;
        }

        return null;
    }

    private void IncrementDailyCounters(IReadOnlyList<ConnectionLimitConfiguration> limits)
    {
        foreach (var limit in limits)
        {
            if (limit.EnforceMaxQueriesPerDay.HasValue)
                _counters.IncrementQueryCount(limit.ConnectionConfigurationId);
        }
    }
    // Why these are explicit and refuse: a data gateway routes a command to a connection using an
    // address the caller supplies alongside it. IGenericService's command surface carries no address,
    // so there is no honest answer -- it fails loud rather than guessing a store.
    string IPlatformService.Id => "DataGateway";

    string IPlatformService.ServiceType => "DataGateway";

    bool IPlatformService.IsAvailable => true;

    Task<IGenericResult<T>> IGenericService.Execute<T>(IGenericCommand command, CancellationToken cancellationToken)
        => Task.FromResult(GenericResult<T>.Failure(
            DataGatewayProviderLog.CommandCarriesNoAddress(_logger)));

    Task<IGenericResult> IGenericService.Execute(IGenericCommand command, CancellationToken cancellationToken)
        => Task.FromResult<IGenericResult>(GenericResult.Failure(
            DataGatewayProviderLog.CommandCarriesNoAddress(_logger)));

}
