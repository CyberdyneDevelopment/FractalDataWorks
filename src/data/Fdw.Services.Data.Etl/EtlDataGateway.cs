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
using Fdw.MessageLogging;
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
/// On exceeded: returns a Failure with the matching MessageLogging result. Never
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
    private readonly DataSetSourceOwners _sourceOwners;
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
    /// <param name="connectionTenants">Whose each connection is, for a data set that a tenant owns (<see cref="DataSetSourceOwners"/>); without it such a data set is not run over a data store.</param>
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
        ISystemRoleConfiguration? systemRoles = null,
        IConnectionTenants? connectionTenants = null)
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
        _sourceOwners = new DataSetSourceOwners(dataSetProvider, dataStoreConfigProvider, dataStoreProvider, connectionConfigProvider, connectionTenants, _logger.ForOwner<DataSetSourceOwners>());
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataGatewayTransaction>> BeginTransaction(
        string connectionName,
        CancellationToken cancellationToken = default)
    {
        DataGatewayLogger<EtlDataGateway>.TransactionScopeOpened(_logger, connectionName);

        // The connection's name is the data store's name too: the transaction refuses a command for a store of any other name.
        var hostDeclared = await IsHostDeclared(connectionName, cancellationToken).ConfigureAwait(false);
        if (!hostDeclared.HasSucceeded(out var isHostDeclared))
            return hostDeclared.PassUp<IDataGatewayTransaction>();

        if (isHostDeclared)
            return await BeginOnHostStore(connectionName, cancellationToken).ConfigureAwait(false);

        var connectionResult = await (_servesHostServices
            ? _platformConnections.Get(connectionName, cancellationToken)
            : _connectionProvider.Get<IDataConnection>(connectionName, cancellationToken)).ConfigureAwait(false);
        if (!connectionResult.HasSucceeded(out var connection) || connection == null)
        {
            return ConnectionFailures.Caused<IDataGatewayTransaction>(
                connectionResult.WithoutValue(),
                DataGatewayLogger<EtlDataGateway>.ConnectionRetrievalFailed(_logger, connectionName, connectionResult.NoValueReason().Message));
        }

        if (connection is not ITransactionalDataConnection transactional)
        {
            return Failure.From(DataGatewayLogger<EtlDataGateway>.TransactionNotSupported(_logger, connectionName));
        }

        var prepared = await UserSessionKeys.Prepare(_authenticationContextAccessor?.Current, cancellationToken).ConfigureAwait(false);
        if (!prepared.IsSuccess)
            return prepared.PassUp<IDataGatewayTransaction>();

        var txnResult = await transactional.BeginTransaction(cancellationToken).ConfigureAwait(false);
        if (!txnResult.HasSucceeded(out var txn))
        {
            return txnResult.Caused(DataGatewayLogger<EtlDataGateway>.BeginTransactionFailed(_logger, connectionName, txnResult.NoValueReason().Message)).WithoutValue().PassUp<IDataGatewayTransaction>();
        }

        if (txn == null)
        {
            return Failure.From(DataGatewayLogger<EtlDataGateway>.BeginTransactionFailed(_logger, connectionName, txnResult.NoValueReason().Message));
        }

        IDataGatewayTransaction scope = new DataGatewayTransaction(
            txn,
            connectionName,
            (command, address, token) => ResolveInUnit(command, address, token),
            _logger);

        return Result<IDataGatewayTransaction>.Succeeded(scope);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => Execute<T>(command, target, useCache: true, cancellationToken);

    /// <inheritdoc/>
    /// <remarks>
    /// A target in a store the host declared (<see cref="IDataStore.DeclaredByHost"/>) is not run here: a non-system
    /// caller is refused, and the system context is sent to the store's configuration gateway (FDW-1068).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<T>> Execute<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.Container, _logger);
        if (!outsideUnit.IsSuccess) return outsideUnit.PassUp<T>();

        var hostDeclared = await IsHostDeclared(target.DataStore, cancellationToken).ConfigureAwait(false);
        if (!hostDeclared.HasSucceeded(out var hostDeclaredValue))
            return hostDeclared.PassUp<T>();

        if (hostDeclaredValue)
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<T>> Execute<T>(
        IDataCommand command, DataStoreTarget target, string? pathOverride, string? containerNameOverride, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.Container, _logger);
        if (!outsideUnit.IsSuccess) return outsideUnit.PassUp<T>();

        if (string.IsNullOrWhiteSpace(pathOverride) && string.IsNullOrWhiteSpace(containerNameOverride))
            return await Execute<T>(command, target, cancellationToken).ConfigureAwait(false);

        // A store the host declared is reached through the configuration gateway, which has no address to replace.
        var hostDeclared = await IsHostDeclared(target.DataStore, cancellationToken).ConfigureAwait(false);
        if (!hostDeclared.HasSucceeded(out var hostDeclaredValue))
            return hostDeclared.PassUp<T>();

        if (hostDeclaredValue)
            return Failure.From(EtlDataGatewayLogger<EtlDataGateway>.AddressOverrideRefused(_logger, target.DataStore, "the store is declared by the host"));

        return await ExecuteAdmitted(
            command,
            target.DataStore,
            async ct =>
            {
                // The declared container is looked up for its shape; only then are the path and name replaced, just before the read.
                var resolved = await ResolveTargetConnection(command, target, ct).ConfigureAwait(false);
                if (!resolved.HasSucceeded(out var resolvedValue))
                    return resolved.PassUp<T>();

                var (declared, connection, connectionId) = resolvedValue;
                var container = ReaddressedContainer.TryMake(declared, pathOverride, containerNameOverride);
                if (container is null)
                    return Failure.From(EtlDataGatewayLogger<EtlDataGateway>.AddressOverrideRefused(
                        _logger, target.DataStore, $"the declared container '{declared.Name}' has {(declared.Path is null ? "no path" : $"a path of the kind '{declared.Path.GetType().Name}'")}, which cannot be read at another place"));

                // A policy of the path judges the address that is read, so it is asked again for the one the container is moved to.
                var admission = ContainerReads.Admission(command, container, Reader, _logger);
                if (!admission.IsSuccess)
                    return admission.PassUp<T>();

                return await RunOnContainer(command, target, connectionId, c => connection.Execute<T>(command, container, c), ct).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
    }

    // Runs one command's work under the limits of the store it targets: a data command and a vectorized one alike, so a
    // connection's limits hold whatever is sent to it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsCodesOfArgument(nameof(run))]
    private async Task<Result<T>> ExecuteAdmitted<T>(
        IGenericCommand command, string dataStore, Func<CancellationToken, Task<Result<T>>> run, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Cancelled.From(ConnectionLimitLog<EtlDataGateway>.OperationCancelled(_logger, Guid.Empty));

        var admitted = Admit(dataStore, command, cancellationToken);
        if (!admitted.HasSucceeded(out var admittedValue))
            return admitted.PassUp<T>();

        // Held until this call returns: a concurrency slot only limits anything while work occupies it.
        using var lease = admittedValue!;
        var limits = lease.Limits;
        if (limits.Count == 0)
            return await run(cancellationToken).ConfigureAwait(false);

        var effectiveCt = ApplyQueryTimeout(limits, cancellationToken, out var timeoutCts);

        try
        {
            var result = await run(effectiveCt).ConfigureAwait(false);

            if (result.HasSucceeded(out _))
                IncrementDailyCounters(limits);

            // A connection may return the cancel instead of throwing it; the catches below judge only a thrown one (FDW-10081).
            return QueryTimeLimit.Judge(result, timeoutCts, FindQueryTimeoutSeconds(limits).GetValueOrDefault(), _logger, cancellationToken);
        }
        // The caller's cancel is caught first, so it wins when the gateway's own timeout fired too (FDW-6064): the caller no longer wants
        // the answer either way, and a cancel is not a failure.
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested && ex is not null)
        {
            return Cancelled.From(ConnectionLimitLog<EtlDataGateway>.OperationCancelled(_logger, Guid.Empty));
        }
        catch (OperationCanceledException ex) when (timeoutCts?.IsCancellationRequested == true && ex is not null)
        {
            int timeoutSecs = FindQueryTimeoutSeconds(limits)!.Value;
            return Failure.From(ConnectionLimitLog<EtlDataGateway>.QueryTimeoutExceeded(_logger, Guid.Empty, timeoutSecs));
        }
        // Neither the caller nor the gateway's timeout asked for it: not a cancel, a failure of what ran under the gateway.
        catch (OperationCanceledException ex) when (ex is not null)
        {
            return Failure.From(ConnectionLimitLog<EtlDataGateway>.CancelledWithoutRequest(_logger, Guid.Empty));
        }
        finally
        {
            timeoutCts?.Dispose();
        }
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<T>> ExecuteWithCache<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken)
    {
        // Before the partition: what the host adds to the caller's session decides what they may see, so it is part of it.
        var prepared = await UserSessionKeys.Prepare(_authenticationContextAccessor?.Current, cancellationToken).ConfigureAwait(false);
        if (!prepared.IsSuccess)
            return prepared.PassUp<T>();

        bool isQuery = command is IQueryCommand;

        bool cacheEnabled = AnswersFromCache(command);

        string? cacheKey = null;
        var cacheCeiling = TimeSpan.MaxValue;
        if (cacheEnabled)
        {
            var connectionTypeResult = await ResolveConnectionType(target, cancellationToken).ConfigureAwait(false);
            if (!connectionTypeResult.HasSucceeded(out var connectionType) || connectionType is null)
                return connectionTypeResult.PassUp<T>();

            var caller = _authenticationContextAccessor?.Current;
            var partition = connectionType.CachePartition(caller);
            cacheCeiling = connectionType.MaxCacheDuration(caller);

            try
            {
                cacheKey = string.Concat(
                    partition, "|", ReaderPartition.Of(caller), "|",
                    CacheKeyBuilder.ComputeCacheKey(command, target), ":", typeof(T).FullName);
            }
            catch (Exception ex)
            {
                return Failure.From(DataGatewayCacheLog<EtlDataGateway>.KeyComputationFailed(_logger, command.CommandType, target.Container, ex.Message));
            }

            if (useCache && _cache!.TryGet<T>(cacheKey, out var cached))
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

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<T>> ReadAndCache<T>(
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

    // Who reads now, as every read of this gateway is judged.
    private ContainerReader Reader => new(_authenticationContextAccessor?.Current, _systemRoles, _options?.PrivilegedReadPermission);

    private void ApplyCacheOutcome<T>(
        IDataCommand command,
        DataStoreTarget target,
        Result<T> result,
        bool isQuery,
        string? cacheKey,
        TimeSpan cacheCeiling,
        long? readFrom)
    {
        if (!CacheEnabled || !result.HasSucceeded(out _))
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

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<T>> ExecuteCore<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken)
    {
        var resolved = await ResolveTargetConnection(command, target, cancellationToken).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue))
            return resolved.PassUp<T>();

        var (dataContainer, connection, connectionId) = resolvedValue;
        return await RunOnContainer(command, target, connectionId, ct => connection.Execute<T>(command, dataContainer, ct), cancellationToken).ConfigureAwait(false);
    }

    // The container a target names and the connection its store reaches it by: what every command run on a store needs
    // before it runs, a data command and a vectorized one alike.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(IDataContainer Container, IDataConnection Connection, Guid ConnectionId)>> ResolveTargetConnection(
        IGenericCommand command, DataStoreTarget target, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(target.DataStore))
            return Failure.From(DataServiceResultCodes.ByName("DataStoreNameRequired"), _logger);

        DataGatewayLogger<EtlDataGateway>.ExecuteContainerEntering(_logger, target.DataStore, target.Path, target.Container);

        var containerResult = await ResolveContainerResult(target, ContainersJoined.By(command, target.Container), cancellationToken).ConfigureAwait(false);
        if (!containerResult.HasSucceeded(out var container))
            return containerResult.PassUp<(IDataContainer, IDataConnection, Guid)>();

        var dataContainer = container;
        if (dataContainer is null)
            return Failure.From(DataGatewayLogger<EtlDataGateway>.ContainerNotFound(_logger, target.Container));

        var readAdmission = ContainerReads.Admission(command, dataContainer, Reader, _logger);
        if (!readAdmission.IsSuccess)
            return readAdmission.PassUp<(IDataContainer, IDataConnection, Guid)>();

        var connectionResult = await ResolveStoreConnection(target.DataStore, cancellationToken).ConfigureAwait(false);
        if (!connectionResult.HasSucceeded(out var connection) || connection.Connection is null)
            return connectionResult.PassUp<(IDataContainer, IDataConnection, Guid)>();

        return Result<(IDataContainer, IDataConnection, Guid)>.Succeeded((dataContainer, connection.Connection, connection.ConnectionId));
    }

    // The connection a data store reaches its data by: what a command needs whether or not it names a container, a scripted
    // command naming none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(Guid ConnectionId, IDataConnection Connection)>> ResolveStoreConnection(string dataStore, CancellationToken cancellationToken)
    {
        // The store's row alone: ConnectionId is a field of it. Reading it whole composed every path,
        // container, field and key under it, a query per collection per row, on every command (FDW-970).
        // A failed read is passed up with its own code; only a store that is not there answers DataStoreNotFoundForSource (FDW-8952).
        var storeResult = (await _dataStoreConfigProvider.Get(dataStore, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(DataGatewayLogger<EtlDataGateway>.DataStoreNotFoundForSource(_logger, dataStore)));
        if (!storeResult.HasSucceeded(out var storeResultValue) || storeResultValue is null)
        {
            return storeResult.PassUp<(Guid, IDataConnection)>();
        }

        // An abstract store (FDW-8723) has no connection, so every command on it is refused here by name, before a connection is looked up.
        var store = storeResultValue!;
        var connectionId = DataStoreConnection.Of(dataStore, store.ConnectionId, store.Implementation, _logger);
        if (!connectionId.HasSucceeded(out var connectionIdValue))
            return connectionId.PassUp<(Guid, IDataConnection)>();

        // The store the platform keeps its own rows in is open to the platform's services alone (FDW-10819). A data set's sources never come here: they take
        // their connections from the general provider, whoever reads the data set.
        var connectionResult = await (_servesHostServices
            ? _platformConnections.Get(connectionIdValue, cancellationToken)
            : _connectionProvider.Get(connectionIdValue, cancellationToken)).ConfigureAwait(false);
        if (!connectionResult.HasSucceeded(out var connection) || connection == null)
        {
            var reason = connectionResult.NoValueReason().Message;
            // The connection provider refused or could not give this connection, so it raised the failure (FDW-4279).
            return ConnectionFailures.RaisedBy<(Guid, IDataConnection)>(
                ConnectionFailures.Caused<IDataConnection>(
                    connectionResult.WithoutValue(),
                    DataGatewayLogger<EtlDataGateway>.DataStoreConnectionNotResolved(_logger, dataStore, connectionIdValue.ToString(), reason)).WithoutValue(),
                connectionIdValue);
        }

        return Result<(Guid, IDataConnection)>.Succeeded((connectionIdValue, connection));
    }

    // Runs one command's work on the container, timed and logged the same for every command.
    [ReturnsResultCodes(90002, 91010)]
    [ReturnsCodesOfArgument(nameof(run))]
    private async Task<Result<T>> RunOnContainer<T>(
        IGenericCommand command, DataStoreTarget target, Guid connectionId, Func<CancellationToken, Task<Result<T>>> run, CancellationToken cancellationToken)
    {
        DataGatewayLogger<EtlDataGateway>.ExecutingContainerCommand(_logger, command.GetType().Name, target.Container, target.DataStore);

        var stopwatch = Stopwatch.StartNew();
        var result = await run(cancellationToken).ConfigureAwait(false);
        stopwatch.Stop();

        if (result.HasSucceeded(out _))
            DataGatewayLogger<EtlDataGateway>.ContainerCommandCompleted(_logger, target.Container, stopwatch.Elapsed.TotalMilliseconds);
        else if (result.IsFailure)
            DataGatewayLogger<EtlDataGateway>.ContainerCommandFailed(_logger, target.Container, result.FailureReason().Message);

        // A failure the connection returned names the connection that raised it, so a run that stops on it can say which connection it came from (FDW-4279).
        return result.IsFailure ? ConnectionFailures.RaisedBy<T>(result.PassUp(), connectionId) : result;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IConnectionType>> ResolveConnectionType(
        DataStoreTarget target,
        CancellationToken cancellationToken)
    {
        if (_connectionConfigProvider is null)
        {
            return Failure.From(DataGatewayCacheLog<EtlDataGateway>.CachePartitionUnavailable(
                    _logger, target.DataStore, "no connection configuration provider is registered"));
        }

        // Both rows alone: the partition needs the store's ConnectionId and the connection's
        // Implementation, and this runs before every cached command's cache is even checked (FDW-970).
        // A failed read is passed up with its own code; only a store that is not there answers CachePartitionUnavailable (FDW-8952).
        var storeResult = (await _dataStoreConfigProvider.Get(target.DataStore, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(DataGatewayCacheLog<EtlDataGateway>.CachePartitionUnavailable(_logger, target.DataStore, "the DataStore could not be resolved")));
        if (!storeResult.HasSucceeded(out var store) || store is null)
        {
            return storeResult.PassUp<IConnectionType>();
        }

        // Before any cache is read: an abstract store (FDW-8723) is refused by name, not as a partition that could not be found.
        var connectionId = DataStoreConnection.Of(target.DataStore, store.ConnectionId, store.Implementation, _logger);
        if (!connectionId.HasSucceeded(out var connectionIdValue))
            return connectionId.PassUp<IConnectionType>();

        var connectionResult = (await _connectionConfigProvider
            .Get(connectionIdValue, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(DataGatewayCacheLog<EtlDataGateway>.CachePartitionUnavailable(_logger, target.DataStore, "the DataStore's connection configuration could not be resolved")));
        if (!connectionResult.HasSucceeded(out var connection) || connection is null)
        {
            return connectionResult.PassUp<IConnectionType>();
        }

        if (string.IsNullOrWhiteSpace(connection.Implementation))
        {
            return Failure.From(DataGatewayCacheLog<EtlDataGateway>.CachePartitionUnavailable(
                    _logger, target.DataStore, "the connection declares no Implementation"));
        }

        if (ReferenceEquals(ConnectionTypes.ByName(connection.Implementation), ConnectionTypes.NotFound))
        {
            return Failure.From(DataGatewayCacheLog<EtlDataGateway>.CachePartitionUnavailable(
                    _logger,
                    target.DataStore,
                    $"connection type '{connection.Implementation}' is not registered"));
        }

        return Result<IConnectionType>.Succeeded(ConnectionTypes.ByName(connection.Implementation));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The container and its connection are resolved as for any command; a store the host declares is read through the configuration gateway,
    /// so it is not offered (<c>PushdownNotOffered</c>) and a planner reads it in memory as before.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PushdownContainer>> Describe(DataStoreTarget target, CancellationToken cancellationToken = default)
    {
        var hostDeclared = await IsHostDeclared(target.DataStore, cancellationToken).ConfigureAwait(false);
        if (!hostDeclared.HasSucceeded(out var hostDeclaredValue))
            return hostDeclared.PassUp<PushdownContainer>();

        if (hostDeclaredValue)
            return Failure.From(DataServiceResultCodes.ByName("PushdownNotOffered"), _logger, ResultDetails.Create("container", target.Container, "dataStore", target.DataStore, "reason", "the host declares this store and reads it through the configuration gateway"));

        var resolved = await ResolveTargetConnection(new QueryCommand<Dictionary<string, object?>>(), target, cancellationToken).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue))
            return resolved.PassUp<PushdownContainer>();

        // A failed read is passed up with its own code; only a store that is not there answers DataStoreNotFoundForSource (FDW-8952).
        var store = (await _dataStoreConfigProvider.Get(target.DataStore, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(DataGatewayLogger<EtlDataGateway>.DataStoreNotFoundForSource(_logger, target.DataStore)));
        return store.HasSucceeded(out var storeValue) && storeValue is { } record
            ? Result<PushdownContainer>.Succeeded(PushdownContainers.Of(record.Id, resolvedValue.Container, resolvedValue.Connection))
            : store.PassUp<PushdownContainer>();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IRecordSource<DataRecord>>> OpenRecordSource(
        IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.Container, _logger);
        if (!outsideUnit.IsSuccess) return outsideUnit.PassUp<IRecordSource<DataRecord>>();

        if (cancellationToken.IsCancellationRequested)
            return Cancelled.From(ConnectionLimitLog<EtlDataGateway>.OperationCancelled(_logger, Guid.Empty));

        var hostDeclared = await IsHostDeclared(target.DataStore, cancellationToken).ConfigureAwait(false);
        if (!hostDeclared.HasSucceeded(out var hostDeclaredValue))
            return hostDeclared.PassUp<IRecordSource<DataRecord>>();

        if (hostDeclaredValue)
            return await OpenOnHostStore(command, target, cancellationToken).ConfigureAwait(false);

        var admitted = Admit(target.DataStore, command, cancellationToken);
        if (!admitted.HasSucceeded(out var admittedValue))
            return admitted.PassUp<IRecordSource<DataRecord>>();

        return await OpenWithinLimits(admittedValue!, command, target, null, null, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The declared container is resolved and its connection found exactly as for any open; then the read goes to the container with its
    /// path and/or name replaced (<see cref="ReaddressedContainer"/>), which keeps the declared fields and keys. A store the host declared
    /// is refused, as the Execute override refuses it: it is reached through its configuration gateway, which has no address to replace.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IRecordSource<DataRecord>>> OpenRecordSource(
        IDataCommand command, DataStoreTarget target, string? pathOverride, string? containerNameOverride, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.Container, _logger);
        if (!outsideUnit.IsSuccess) return outsideUnit.PassUp<IRecordSource<DataRecord>>();

        if (string.IsNullOrWhiteSpace(pathOverride) && string.IsNullOrWhiteSpace(containerNameOverride))
            return await OpenRecordSource(command, target, cancellationToken).ConfigureAwait(false);

        if (cancellationToken.IsCancellationRequested)
            return Cancelled.From(ConnectionLimitLog<EtlDataGateway>.OperationCancelled(_logger, Guid.Empty));

        var hostDeclared = await IsHostDeclared(target.DataStore, cancellationToken).ConfigureAwait(false);
        if (!hostDeclared.HasSucceeded(out var hostDeclaredValue))
            return hostDeclared.PassUp<IRecordSource<DataRecord>>();

        if (hostDeclaredValue)
            return Failure.From(EtlDataGatewayLogger<EtlDataGateway>.AddressOverrideRefused(_logger, target.DataStore, "the store is declared by the host"));

        var admitted = Admit(target.DataStore, command, cancellationToken);
        if (!admitted.HasSucceeded(out var admittedValue))
            return admitted.PassUp<IRecordSource<DataRecord>>();

        return await OpenWithinLimits(admittedValue!, command, target, pathOverride, containerNameOverride, cancellationToken).ConfigureAwait(false);
    }

    // What the limits hold has to outlive this call: the connection returns once the cursor is open and
    // the rows are read afterwards. So on success the lease (concurrency slots) and the timeout source are
    // handed to the returned source, which keeps them until the caller disposes the cursor; on any other
    // exit they are released here. A connection with nothing to keep enforcing gets its cursor back as is.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IRecordSource<DataRecord>>> OpenWithinLimits(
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
            if (!opened.HasSucceeded(out var openedValue))
                return QueryTimeLimit.Judge(opened, timeoutCts, timeoutSeconds.GetValueOrDefault(), _logger, cancellationToken);

            IncrementDailyCounters(limits);

            if (timeoutCts is null && !lease.HoldsSlots)
                return opened;

            handedOver = true;
            return Result<IRecordSource<DataRecord>>.Succeeded(new LimitedRecordSource(openedValue!, lease, timeoutCts, timeoutSeconds.GetValueOrDefault(), _logger));
        }
        // The caller's cancel is caught first, so it wins when the gateway's own timeout fired too (FDW-6064): the caller no longer wants
        // the answer either way, and a cancel is not a failure.
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested && ex is not null)
        {
            return Cancelled.From(ConnectionLimitLog<EtlDataGateway>.OperationCancelled(_logger, Guid.Empty));
        }
        catch (OperationCanceledException ex) when (timeoutCts?.IsCancellationRequested == true && ex is not null)
        {
            return Failure.From(ConnectionLimitLog<EtlDataGateway>.QueryTimeoutExceeded(_logger, Guid.Empty, timeoutSeconds.GetValueOrDefault()));
        }
        // Neither the caller nor the gateway's timeout asked for it: not a cancel, a failure of what ran under the gateway.
        catch (OperationCanceledException ex) when (ex is not null)
        {
            return Failure.From(ConnectionLimitLog<EtlDataGateway>.CancelledWithoutRequest(_logger, Guid.Empty));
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IRecordSource<DataRecord>>> OpenRecordSourceCore(
        IDataCommand command, DataStoreTarget target, string? pathOverride, string? containerNameOverride, CancellationToken cancellationToken)
    {
        DataGatewayLogger<EtlDataGateway>.OpeningRecordSource(_logger, target.DataStore, target.Container);

        var resolved = await ResolveTargetConnection(command, target, cancellationToken).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue))
            return resolved.PassUp<IRecordSource<DataRecord>>();

        var (declared, connection, connectionId) = resolvedValue;
        IDataContainer container = declared;
        if (!string.IsNullOrWhiteSpace(pathOverride) || !string.IsNullOrWhiteSpace(containerNameOverride))
        {
            if (ReaddressedContainer.TryMake(declared, pathOverride, containerNameOverride) is not { } readdressed)
                return Failure.From(EtlDataGatewayLogger<EtlDataGateway>.AddressOverrideRefused(
                    _logger, target.DataStore, $"the declared container '{declared.Name}' has {(declared.Path is null ? "no path" : $"a path of the kind '{declared.Path.GetType().Name}'")}, which cannot be read at another place"));

            // A policy of the path judges the address that is read, so it is asked again for the one the container is moved to.
            var admission = ContainerReads.Admission(command, readdressed, Reader, _logger);
            if (!admission.IsSuccess)
                return admission.PassUp<IRecordSource<DataRecord>>();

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
        if (result.HasSucceeded(out _))
            DataGatewayLogger<EtlDataGateway>.RecordSourceOpened(_logger, target.DataStore, target.Container);

        return result;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<T>> Execute<T>(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.DataSet, _logger);
        if (!outsideUnit.IsSuccess) return outsideUnit.PassUp<T>();

        var stated = ContainerReads.DataSetAdmission(command, target.DataSet, _logger);
        if (!stated.IsSuccess) return stated.PassUp<T>();

        var resolved = await ResolveDataSet(target, cancellationToken).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue))
            return resolved.PassUp<T>();

        var (strategy, context) = resolvedValue;
        return await strategy.Execute<T>(context, command, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IRecordSource<DataRecord>>> OpenRecordSource(
        IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.DataSet, _logger);
        if (!outsideUnit.IsSuccess) return outsideUnit.PassUp<IRecordSource<DataRecord>>();

        var stated = ContainerReads.DataSetAdmission(command, target.DataSet, _logger);
        if (!stated.IsSuccess) return stated.PassUp<IRecordSource<DataRecord>>();

        var resolved = await ResolveDataSet(target, cancellationToken).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue))
            return resolved.PassUp<IRecordSource<DataRecord>>();

        var (strategy, context) = resolvedValue;
        return await StableRead.OpenDataSet(command, strategy, context, _logger, cancellationToken).ConfigureAwait(false);
    }

    // The data set, admitted, and the kind that runs it: what every command on a data set needs before it runs.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(IDataSetType Strategy, DataSetExecutionContext Context)>> ResolveDataSet(
        DataSetTarget target, CancellationToken cancellationToken)
    {
        var cfgResult = await _dataSetProvider.Get(target.DataSet, cancellationToken).ConfigureAwait(false);
        if (!cfgResult.HasSucceeded(out var cfg))
            return cfgResult.PassUp<(IDataSetType, DataSetExecutionContext)>();
        if (cfg is null)
            return Failure.From(DataGatewayLogger<EtlDataGateway>.DataSetNotFound(_logger, target.DataSet, DataGatewayLogger<EtlDataGateway>.DataSetNotVisibleReason));

        var config = cfg;

        if (_dataStoreProvider is null)
            return Failure.From(DataGatewayLogger<EtlDataGateway>.DataSetNotFound(_logger, target.DataSet, "IDataStoreProvider is not available; cannot execute a DataSet"));

        var sourcesAdmitted = await AdmitSources(config, cancellationToken).ConfigureAwait(false);
        if (!sourcesAdmitted.IsSuccess)
            return sourcesAdmitted.PassUp<(IDataSetType, DataSetExecutionContext)>();

        if (string.IsNullOrWhiteSpace(config.Implementation))
            return Failure.From(DataGatewayLogger<EtlDataGateway>.DataSetNotFound(_logger, target.DataSet, "DataSet configuration has no Implementation (strategy kind)"));

        var strategy = DataSetTypes.ByName(config.Implementation);
        if (ReferenceEquals(strategy, DataSetTypes.NotFound))
            return Failure.From(DataGatewayLogger<EtlDataGateway>.DataSetNotFound(_logger, target.DataSet, $"DataSet strategy type '{config.Implementation}' is not a registered DataSetTypes member"));

        DataGatewayLogger<EtlDataGateway>.RoutingToDataSet(_logger, target.DataSet);
        return Result<(IDataSetType, DataSetExecutionContext)>.Succeeded((strategy, new DataSetExecutionContext(config, _connectionProvider, _dataStoreProvider, _predicatePushdown, _fieldTransformations, _logger, Reader, this, _graphRunner, _federation, _joinPolicy)));
    }



    // ============================================================
    // Host-declared stores (FDW-1068)
    // ============================================================

    // Whether the store a target names is one the host declared in configurationSchema.json. Read off the store
    // itself (IDataStore.DeclaredByHost), which the configuration gateway that built it set; never off its name. A
    // name that resolves to no store is not a host store: the read goes on and fails where it always did. A lookup that broke says nothing about
    // the store, so it is a failure and the command is refused, never read as "not the host's", which would let a caller past the protection of a
    // host store whose flag could not be read (FDW-4281 fixed this in the ETL gateway; FDW-3630).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> IsHostDeclared(string? dataStoreName, CancellationToken cancellationToken)
    {
        if (_dataStoreProvider is null || string.IsNullOrWhiteSpace(dataStoreName))
            return Result<bool>.Succeeded(false);

        // The store's row and not its tree (FDW-4253): this runs for every command, and building a 500-container store to read one flag was the
        // first thing a command waited for.
        var store = await _dataStoreProvider.GetReference(dataStoreName, cancellationToken).ConfigureAwait(false);
        // Why failure or cancel only (FDW-8212): 1.x answered null or a success holding null for a store with no row, both "not declared"; on 2.0
        // that is a None, which IsSuccess does not count, and it must not pass up as an answer that is not a bool.
        if (store.IsFailure || store.IsCancelled)
            return FailureCategory.IsMissing(store) ? Result<bool>.Succeeded(false) : store.PassUp<bool>();

        return Result<bool>.Succeeded(store.HasSucceeded(out var storeValue) && storeValue is { DeclaredByHost: true });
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IConfigurationGateway> HostStoreGateway(string dataStoreName, string container)
    {
        if (_authenticationContextAccessor?.Current is not { IsSystemContext: true })
        {
            if (!_servesHostServices)
            {
                return Failure.From(
                    DataServiceResultCodes.ByName("HostDeclaredStoreRefused"), _logger,
                    ResultDetails.Create("dataStore", dataStoreName, "container", container));
            }

            DataGatewayLogger<EtlDataGateway>.HostServiceReachesDeclaredStore(_logger, dataStoreName, container);
        }

        if (_configurationGateways is null)
        {
            return Failure.From(DataServiceResultCodes.ByName("NoConfigurationGateway"), _logger, ResultDetails.Create("ConnectionName", dataStoreName, "Registered", "no configuration gateway provider was given to this data gateway"));
        }

        return _configurationGateways.Get(dataStoreName);
    }

    // A configuration gateway keeps every read; this gateway keeps only those whose command asks for it. The command's choice holds here too, so a
    // queue, a claim or a run's events on a declared store is read fresh, as on a stored one (FDW-10424).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<T>> ExecuteOnHostStore<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken)
    {
        var gateway = HostStoreGateway(target.DataStore, target.Container);
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp<T>();

        return await gatewayValue!.Execute<T>(command, target, useCache && CachePolicy.IsEnabled(command), cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IDataGatewayTransaction>> BeginOnHostStore(string dataStoreName, CancellationToken cancellationToken)
    {
        var gateway = HostStoreGateway(dataStoreName, string.Empty);
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp<IDataGatewayTransaction>();

        return await gatewayValue!.BeginTransaction(dataStoreName, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IRecordSource<DataRecord>>> OpenOnHostStore(
        IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken)
    {
        var gateway = HostStoreGateway(target.DataStore, target.Container);
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp<IRecordSource<DataRecord>>();

        return await gatewayValue!.OpenRecordSource(command, target, cancellationToken).ConfigureAwait(false);
    }

    // A data set over a host store would hand its rows to whoever may read the data set, so a non-system caller is
    // refused when any source sits in one. The system context runs the data set as it always has. A data set of a tenant
    // reads only what its tenant may read, whoever asks, the system context included (DataSetSourceOwners).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> AdmitSources(IDataSetImplementationConfiguration config, CancellationToken cancellationToken)
    {
        var owned = await _sourceOwners.Admit(config, cancellationToken).ConfigureAwait(false);
        if (!owned.IsSuccess)
            return owned;

        if (_authenticationContextAccessor?.Current is { IsSystemContext: true })
            return Result.Succeeded();

        foreach (var source in config.Sources)
        {
            var hostDeclared = await IsHostDeclared(source.DataStoreName, cancellationToken).ConfigureAwait(false);
            if (!hostDeclared.HasSucceeded(out var hostDeclaredValue))
                return hostDeclared.PassUp();

            if (hostDeclaredValue)
            {
                return Failure.From(DataServiceResultCodes.ByName("HostDeclaredStoreRefused"), _logger, ResultDetails.Create("dataStore", source.DataStoreName, "container", source.ContainerName));
            }
        }

        return Result.Succeeded();
    }

    // The container a command of a unit of work names, after the same check of who may read it as a command outside one gets.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IDataContainer>> ResolveInUnit(IDataCommand command, DataStoreTarget target, CancellationToken ct)
    {
        var resolved = await ResolveContainerResult(target, ContainersJoined.By(command, target.Container), ct).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var container) || container is null)
            return resolved;

        var admission = ContainerReads.Admission(command, container, Reader, _logger);
        return admission.IsSuccess ? resolved : admission.PassUp<IDataContainer>();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IDataContainer>> ResolveContainerResult(DataStoreTarget target, IReadOnlyCollection<string> joined, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(target.Container))
            return Failure.From(DataGatewayLogger<EtlDataGateway>.ContainerNotFound(_logger, target.Container));

        if (string.IsNullOrWhiteSpace(target.DataStore))
            return Failure.From(DataServiceResultCodes.ByName("DataStoreNameRequired"), _logger);

        if (_dataStoreProvider is null)
            return Failure.From(DataGatewayLogger<EtlDataGateway>.DataStoreProviderUnavailable(_logger));

        // A command that joins names more containers than its own, and the translator finds a join target among the containers of the store this one
        // came from (FDW-4328); a command that joins nothing asks for its container alone.
        var containerResult = await (joined.Count == 0
                ? _dataStoreProvider.Get(target.DataStore, target.Path ?? string.Empty, target.Container, ct)
                : _dataStoreProvider.Get(target.DataStore, target.Path ?? string.Empty, target.Container, joined, ct))
            .ConfigureAwait(false);

        if (!containerResult.HasSucceeded(out var container))
            return containerResult.PassUp<IDataContainer>();
        if (container is null)
            return Failure.From(DataGatewayLogger<EtlDataGateway>.ContainerNotFound(_logger, target.Container));

        return Result<IDataContainer>.Succeeded(container);
    }

    // The limit gate every DataStoreTarget read goes through -- Execute and OpenRecordSource both admit
    // here, so a streamed read is held to exactly the limits a buffered one is (FDW-947). On success the
    // lease carries the limits that applied and any concurrency slots taken, and the caller disposes it
    // when the work is finished. A limit that cannot be read is a refusal, not "no limit" (FDW-949); an
    // empty list is the normal state of a connection nobody has limited.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<ConnectionLimitLease> Admit(string connectionName, IGenericCommand command, CancellationToken cancellationToken)
    {
        var limitsResult = _limitResolver.Resolve(connectionName, cancellationToken);
        if (!limitsResult.HasSucceeded(out var limits))
        {
            return limitsResult.Caused(ConnectionLimitLog<EtlDataGateway>.LimitResolutionFailed(_logger, Guid.Empty, (limitsResult.IsFailure ? limitsResult.FailureReason().Message : limitsResult.CurrentMessage ?? string.Empty))).WithoutValue().PassUp<ConnectionLimitLease>();
        }

        var lease = new ConnectionLimitLease(limits!);
        if (lease.Limits.Count == 0)
        {
            ConnectionLimitLog<EtlDataGateway>.NoLimitsConfigured(_logger, Guid.Empty);
            return Result<ConnectionLimitLease>.Succeeded(lease);
        }

        foreach (var limit in lease.Limits)
        {
            if (CheckLimit(limit, command, lease) is { IsSuccess: false } refusal)
            {
                // Slots taken by an earlier limit, or an earlier check of this one, go back.
                lease.Dispose();
                return refusal.PassUp<ConnectionLimitLease>();
            }
        }

        return Result<ConnectionLimitLease>.Succeeded(lease);
    }

    [ReturnsResultCodes(131000, 151000)]
    [ReturnsResultCodeRange(151004, 151005)]
    private Result CheckLimit(
        ConnectionLimitConfiguration limit,
        IGenericCommand command,
        ConnectionLimitLease lease)
    {
        var baseCfg = limit;

        if (baseCfg.EnforceMaxPerSecond.HasValue)
        {
            var rateResult = CheckRateLimit(baseCfg);
            if (!rateResult.IsSuccess)
                return rateResult;
        }

        if (baseCfg.EnforceMaxConcurrent.HasValue)
        {
            var concurrencyResult = CheckConcurrency(baseCfg, lease);
            if (!concurrencyResult.IsSuccess)
                return concurrencyResult;
        }

        if (baseCfg.EnforceMaxRows.HasValue)
        {
            var sizeResult = CheckMaxResultSize(baseCfg, command);
            if (!sizeResult.IsSuccess)
                return sizeResult;
        }

        if (baseCfg.EnforceMaxQueriesPerDay.HasValue)
        {
            var budgetResult = CheckDailyBudget(baseCfg);
            if (!budgetResult.IsSuccess)
                return budgetResult;
        }

        return Result.Succeeded();
    }

    // A bucket whose burst is not stated holds one second of its rate: that is what the rate means, not a stand-in for a missing value.
    private static double BurstSize(ConnectionLimitConfiguration limit, int maxPerSecond)
    {
        if (limit.EnforceBurstSize is { } stated)
            return stated;

        return maxPerSecond;
    }

    [ReturnsResultCodes(151000)]
    private Result CheckRateLimit(ConnectionLimitConfiguration limit)
    {
        int maxPerSecond = limit.EnforceMaxPerSecond!.Value;
        double burst = BurstSize(limit, maxPerSecond);
        if (_limitGates.TryTake(limit, maxPerSecond, burst, out var tokensLeft))
            return Result.Succeeded();

        double rate = maxPerSecond - tokensLeft;
        return Failure.From(ConnectionLimitLog<EtlDataGateway>.RateExceeded(_logger, limit.ConnectionConfigurationId, rate, maxPerSecond));
    }

    // Takes a slot and leaves it taken: the lease hands it back when the call finishes or the cursor is
    // disposed. This used to Wait(0) and Release() straight away, which never held a slot and so could
    // never refuse anything (FDW-949).
    [ReturnsResultCodes(151005)]
    private Result CheckConcurrency(ConnectionLimitConfiguration limit, ConnectionLimitLease lease)
    {
        int maxConcurrent = limit.EnforceMaxConcurrent!.Value;
        var semaphore = _limitGates.Gate(limit, maxConcurrent);

        if (!semaphore.Wait(0))
        {
            return Failure.From(ConnectionLimitLog<EtlDataGateway>.ConcurrencyBlocked(
                    _logger,
                    limit.ConnectionConfigurationId,
                    maxConcurrent - semaphore.CurrentCount,
                    maxConcurrent));
        }

        lease.Hold(semaphore);
        return Result.Succeeded();
    }

    [ReturnsResultCodes(131000)]
    private Result CheckMaxResultSize(ConnectionLimitConfiguration limit, IGenericCommand command)
    {
        int maxRows = limit.EnforceMaxRows!.Value;

        // A nearest search asks for its rows by count, as a page does.
        if (command is INearestCommand nearest && nearest.Take > maxRows)
        {
            return Failure.From(ConnectionLimitLog<EtlDataGateway>.MaxResultSizeExceeded(_logger, limit.ConnectionConfigurationId, nearest.Take, maxRows));
        }

        if (command is IQueryCommand qc && qc.Paging is not null)
        {
            if (qc.Paging.Take is { } requested && requested > maxRows)
                return Failure.From(ConnectionLimitLog<EtlDataGateway>.MaxResultSizeExceeded(
                        _logger,
                        limit.ConnectionConfigurationId,
                        requested,
                        maxRows));
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodes(151004)]
    private Result CheckDailyBudget(ConnectionLimitConfiguration limit)
    {
        var queries = _counters.ReadQueryCount(limit.ConnectionConfigurationId);

        if (limit.EnforceMaxQueriesPerDay.HasValue && queries >= limit.EnforceMaxQueriesPerDay.Value)
            return Failure.From(ConnectionLimitLog<EtlDataGateway>.DailyQueryBudgetExhausted(
                    _logger,
                    limit.ConnectionConfigurationId,
                    queries,
                    limit.EnforceMaxQueriesPerDay.Value));
        return Result.Succeeded();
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

    [ReturnsResultCodes(61034)]
    Task<Result<T>> IGenericService.Execute<T>(IGenericCommand command, CancellationToken cancellationToken)
        => Task.FromResult<Result<T>>(Failure.From(DataGatewayProviderLog<EtlDataGateway>.CommandCarriesNoAddress(_logger)));

    [ReturnsResultCodes(61034)]
    Task<Result> IGenericService.Execute(IGenericCommand command, CancellationToken cancellationToken)
        => Task.FromResult<Result>(Failure.From(DataGatewayProviderLog<EtlDataGateway>.CommandCarriesNoAddress(_logger)));

}
