using System;
using Fdw.Services.Abstractions;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Caching;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Caching;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Data.DataNodes;
using Fdw.Services.Data.Logging;
using Fdw.Services.SecretManagers.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Fdw.Abstractions;
namespace Fdw.Services.Data;

/// <summary>
/// IConfigurationGateway implementation. Resolves its own IDataConnection from
/// <see cref="IConnectionFactory"/> and the ConfigurationDb entry in
/// the deserialized <see cref="Configuration.ConfigurationSchema"/>. Configuration reads execute directly
/// on this connection — never through DataGatewayService — so there is no risk of
/// recursion when ConfigurationGatewayDataStoreProvider resolves containers at startup.
/// </summary>
/// <remarks>
/// Cascade orchestration: when a command has Cascade=true, Execute resolves the parent container
/// via the IDataNode tree, fires follow-up queries for each child container whose FK key points to
/// the parent, and populates the matching collection property on each parent POCO via reflection.
/// </remarks>
public sealed partial class ConfigurationGateway : IConfigurationGateway, IDerivedConfigurationCache, IDatabaseGenerationSource
{
    /// <inheritdoc />
    public string ConnectionName { get; }
    private const string ConnectionTypeMsSql = "MsSql";
    private const string ConnectionTypePostgreSql = "PostgreSql";

    private readonly ILogger<ConfigurationGateway> _logger;
    // The connection kind's own implementation provider, which ConfigurationGatewayTypes.Build makes from the kind's factory and the secret managers the host's
    // schema declares (FDW-6360): the same provider every other caller reaches this connection type through, for every host. The gateway does not resolve
    // secrets itself: that is the provider's job, here as everywhere.
    private readonly IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration> _connectionProvider;
    private readonly ConfigurationSchema _schema;


    private readonly Lazy<IReadOnlyList<IDataStore>> _dataStores;

    private readonly DataGatewayResultCache? _cache;
    private readonly MainDataGatewayConfiguration? _options;
    private readonly ICacheChangePublisher? _publisher;
    private readonly Func<bool> _keepsEmptyReads;

    private readonly IAuthenticationContextAccessor? _authenticationContextAccessor;

    private readonly Lazy<IGenericResult<IConnectionType>> _connectionTypeLazy;

    // The reads of the derived-value build running on this async flow, or null when none is. Per flow and not
    // a field of the gateway, which every request shares: a read by another request while a build runs must
    // not be mixed into that build's tags, and a read by the build must not be lost from them.
    private readonly AsyncLocal<DerivedScope?> _derivedScope = new();

    /// <summary>
    /// Initializes a new instance of <see cref="ConfigurationGateway"/>.
    /// </summary>
    /// <param name="connectionName">The configuration connection this gateway reads and writes.</param>
    /// <param name="connectionProvider">The Connection implementation provider that opens ConfigurationDb.</param>
    /// <param name="schema">
    /// Deserialized <see cref="ConfigurationSchema"/> from <c>configurationSchema.json</c>.
    /// Registered as a singleton via <see cref="ConfigurationGatewayTypes"/>, one per connection
    /// declared in the schema.
    /// </param>
    /// <param name="logger">Logger (optional — falls back to NullLogger).</param>
    /// <param name="cache">Optional process-wide result cache. When null caching is disabled.</param>
    /// <param name="options">Optional gateway options (EnableCache knob). When null caching is disabled.</param>
    /// <param name="authenticationContextAccessor">
    /// Optional accessor for the calling principal, used to partition cached results by the
    /// visibility scope their session reads under. Optional for the same reason the connection
    /// layer's own accessor is: a null accessor yields a null context, which every session-context
    /// scheme must govern, so the partition still names exactly what the session will apply.
    /// </param>
    /// <param name="publisher">
    /// Tells the other processes which configuration changed, so their caches drop it too (FDW-4782). Null only
    /// for a gateway whose store no other process caches, such as the server tier's file store.
    /// </param>
    public ConfigurationGateway(
        string connectionName,
        IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration> connectionProvider,
        ConfigurationSchema schema,
        ILogger<ConfigurationGateway>? logger = null,
        DataGatewayResultCache? cache = null,
        MainDataGatewayConfiguration? options = null,
        IAuthenticationContextAccessor? authenticationContextAccessor = null,
        ICacheChangePublisher? publisher = null)
        : this(connectionName, connectionProvider, schema, logger, cache, options, authenticationContextAccessor, publisher,
            () => ConfigurationGatewayTypes.KeepEmptyReads, builtTree: null)
    {
    }

    /// <summary>
    /// Initializes a gateway whose declared data store tree was already built, so nothing is built twice (FDW-6433).
    /// </summary>
    /// <param name="connectionName">The configuration connection this gateway reads and writes.</param>
    /// <param name="connectionProvider">The Connection implementation provider that opens ConfigurationDb.</param>
    /// <param name="schema">The host's schema.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="cache">Optional process-wide result cache.</param>
    /// <param name="options">Optional gateway options.</param>
    /// <param name="authenticationContextAccessor">Optional accessor for the calling principal.</param>
    /// <param name="publisher">Tells the other processes which configuration changed.</param>
    /// <param name="keepsEmptyReads">Whether the host keeps a read that found nothing (FDW-9956), asked at each read.</param>
    /// <param name="builtTree">The whole tree <see cref="BuildFromSchema"/> built from <paramref name="schema"/>, or null when the gateway is to build it on first read.</param>
    internal ConfigurationGateway(
        string connectionName,
        IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration> connectionProvider,
        ConfigurationSchema schema,
        ILogger<ConfigurationGateway>? logger,
        DataGatewayResultCache? cache,
        MainDataGatewayConfiguration? options,
        IAuthenticationContextAccessor? authenticationContextAccessor,
        ICacheChangePublisher? publisher,
        Func<bool> keepsEmptyReads,
        IReadOnlyList<IDataStore>? builtTree)
    {
        ConnectionName = string.IsNullOrWhiteSpace(connectionName)
            ? throw new ArgumentNullException(nameof(connectionName))
            : connectionName;
        _connectionProvider = connectionProvider;
        _schema = schema;
        _logger = logger ?? NullLogger<ConfigurationGateway>.Instance;
        _cache = cache;
        _options = options;
        _authenticationContextAccessor = authenticationContextAccessor;
        _publisher = publisher;
        _keepsEmptyReads = keepsEmptyReads;

        _connectionTypeLazy = new Lazy<IGenericResult<IConnectionType>>(
            ResolveConnectionType,
            LazyThreadSafetyMode.ExecutionAndPublication);

        _dataStores = new Lazy<IReadOnlyList<IDataStore>>(
            () => builtTree is not null ? builtTree : DeclaredTree(_schema, _logger),
            LazyThreadSafetyMode.ExecutionAndPublication);

        ConfigurationGatewayLog.Initialised(_logger, ConnectionName);
    }

    /// <summary>
    /// Gets the IDataStore tree built from the ConfigurationSchema.
    /// Consumed by <see cref="ConfigurationContainerLookup"/> without a separate registration.
    /// </summary>
    public IReadOnlyList<IDataStore> DataStores => _dataStores.Value;

    /// <inheritdoc/>
    public Guid? SystemContextTenant
        => _authenticationContextAccessor?.Current is { IsSystemContext: true } context ? context.ActiveTenantId : null;

    /// <inheritdoc/>
    public Guid? ActiveTenant => _authenticationContextAccessor?.Current?.ActiveTenantId;

    /// <inheritdoc/>
    public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => Execute<T>(command, target, useCache: true, cancellationToken);

    /// <inheritdoc/>
    public async Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.Container, _logger);
        if (outsideUnit.IsFailure) return outsideUnit.ToNewResult<T>();

        string? cacheKey = null;
        IReadOnlyList<string> readTags = [];
        var cacheCeiling = TimeSpan.MaxValue;
        var keepsEmpty = false;
        // A claim (FDW-9487) holds the rows it reads for its unit of work, so it is read every time and never answered from the cache.
        if (CacheEnabled && command is IQueryCommand { ClaimsRows: false } query)
        {
            // Everything the read reads is a tag its entry is dropped by: its own container and each container it
            // joins (FDW-4782). A join to a container the schema does not declare fails, as the rows read does.
            var tags = RowTags(query, target);
            if (!tags.IsSuccess || tags.Value is not { } joinedTags)
                return tags.ToNewResult<T>();

            readTags = joinedTags;

            // Recorded on entry, whoever ends up running the read: a call answered from the cache, or one that
            // joins a read already in flight, still made this read, and a derived value being built depends on it.
            RecordForDerivedBuild(readTags);

            var prepared = await PrepareCaller(cancellationToken).ConfigureAwait(false);
            if (prepared.IsFailure)
                return prepared.ToNewResult<T>();

            var key = CacheKeyFor(command, target, typeof(T).FullName);
            if (!key.IsSuccess)
                return key.ToNewResult<T>();

            cacheKey = key.Value.Key;
            cacheCeiling = key.Value.Ceiling;
            keepsEmpty = key.Value.KeepsEmpty;

            if (useCache && _cache!.TryGet<T>(cacheKey, out var cached) && cached is not null)
            {
                ConfigurationGatewayLog.CachedRead(_logger, target.DataStore, target.Path, target.Container);
                return cached;
            }
        }

        // Concurrent misses for one key are one read: the call that leads reads and caches, the others wait
        // for it. A forced refresh (useCache false) reads for itself.
        if (cacheKey is not null && useCache)
        {
            return await _cache!.Coalesce(
                cacheKey,
                () => ReadAndCache<T>(command, target, cacheKey, readTags, cacheCeiling, keepsEmpty, cancellationToken),
                cancellationToken).ConfigureAwait(false);
        }

        return await ReadAndCache<T>(command, target, cacheKey, readTags, cacheCeiling, keepsEmpty, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IGenericResult<T>> ReadAndCache<T>(
        IDataCommand command,
        DataStoreTarget target,
        string? cacheKey,
        IReadOnlyList<string> readTags,
        TimeSpan cacheCeiling,
        bool keepsEmpty,
        CancellationToken cancellationToken)
    {
        if (cacheKey is null)
        {
            var written = await ExecuteCore<T>(command, target, cancellationToken).ConfigureAwait(false);
            ApplyWriteOutcome(command, target, written);
            return written;
        }

        // The clock before the read: a write that lands while it runs keeps its result out of the cache (FDW-4782).
        var readFrom = _cache!.Now();
        var result = await ExecuteCore<T>(command, target, cancellationToken).ConfigureAwait(false);

        KeepRead(command, result, cacheKey, readTags, cacheCeiling, keepsEmpty, readFrom);
        return result;
    }

    // Reads what the host adds to the caller's session, which is part of the caller's partition and of the session of every connection opened for them.
    private Task<IGenericResult> PrepareCaller(CancellationToken cancellationToken)
        => UserSessionKeys.Prepare(_authenticationContextAccessor?.Current, cancellationToken);

    // The caller's partition of this configuration connection, the longest the caller may be shown a cached answer,
    // and whether a read of the caller's that found nothing may be kept. The one place these are worked out, so that
    // no entry this gateway keeps, a read or a derived value, is keyed by anything else.
    private IGenericResult<CallerScope> CallerCacheScope(string commandType, string container)
    {
        var connectionTypeResult = _connectionTypeLazy.Value;
        if (!connectionTypeResult.IsSuccess || connectionTypeResult.Value is null)
            return connectionTypeResult.ToNewResult<CallerScope>();

        var authenticationContext = _authenticationContextAccessor?.Current;

        try
        {
            return GenericResult<CallerScope>.Success(new CallerScope(
                connectionTypeResult.Value.CachePartition(authenticationContext),
                connectionTypeResult.Value.MaxCacheDuration(authenticationContext),
                connectionTypeResult.Value.KeepsEmptyReads(authenticationContext) && _keepsEmptyReads()));
        }
        catch (Exception ex)
        {
            return GenericResult<CallerScope>.Failure(
                DataGatewayCacheLog.KeyComputationFailed(_logger, commandType, container, ex.Message));
        }
    }

    // The key a read is cached under, and the longest its caller may be shown a cached answer. The key starts
    // with the caller's partition, so what one caller may see is never served to another: every entry this
    // gateway keeps is keyed from CallerCacheScope, and none without the partition.
    private IGenericResult<(string Key, TimeSpan Ceiling, bool KeepsEmpty)> CacheKeyFor(IDataCommand command, DataStoreTarget target, string? resultType)
    {
        var scope = CallerCacheScope(command.CommandType, target.Container);
        if (!scope.IsSuccess)
            return scope.ToNewResult<(string Key, TimeSpan Ceiling, bool KeepsEmpty)>();

        try
        {
            return GenericResult<(string Key, TimeSpan Ceiling, bool KeepsEmpty)>.Success((
                string.Concat(
                    scope.Value!.Partition,
                    "|_cfg|", CacheKeyBuilder.ComputeCacheKey(command, target), ":", resultType),
                scope.Value.Ceiling,
                scope.Value.KeepsEmptyReads));
        }
        catch (Exception ex)
        {
            return GenericResult<(string Key, TimeSpan Ceiling, bool KeepsEmpty)>.Failure(
                DataGatewayCacheLog.KeyComputationFailed(_logger, command.CommandType, target.Container, ex.Message));
        }
    }

    // The key a derived value is kept under: the caller's partition, then what the value is and what kind.
    private IGenericResult<(string Key, TimeSpan Ceiling, bool KeepsEmpty)> DerivedKeyFor(string name, string? resultType)
    {
        var scope = CallerCacheScope("Derive", name);
        if (!scope.IsSuccess)
            return scope.ToNewResult<(string Key, TimeSpan Ceiling, bool KeepsEmpty)>();

        return GenericResult<(string Key, TimeSpan Ceiling, bool KeepsEmpty)>.Success((
            string.Concat(scope.Value!.Partition, "|_derived|", name, ":", resultType),
            scope.Value.Ceiling,
            scope.Value.KeepsEmptyReads));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<T>> Derive<T>(
        string name,
        Func<Task<IGenericResult<T>>> build,
        Func<T, bool> isWorthKeeping,
        CancellationToken cancellationToken = default)
    {
        // With the cache off nothing is kept, as for every read this gateway makes.
        if (!CacheEnabled)
            return await build().ConfigureAwait(false);

        var prepared = await PrepareCaller(cancellationToken).ConfigureAwait(false);
        if (prepared.IsFailure)
            return prepared.ToNewResult<T>();

        var key = DerivedKeyFor(name, typeof(T).FullName);
        if (!key.IsSuccess)
            return key.ToNewResult<T>();

        var cacheKey = key.Value.Key;
        var ceiling = key.Value.Ceiling;
        var keepsEmpty = key.Value.KeepsEmpty;

        var arrived = _cache!.Now();

        // The call that is to lead looks again first: a build that ended since this call last looked has kept its value (FDW-10477).
        Task<IGenericResult<DerivedEntry<T>>> Built() => _cache.CoalesceBuild(
            cacheKey,
            () => _cache.TryGet<DerivedEntry<T>>(cacheKey, out var kept) && kept is { Value: { } entry } && !ChangedBeforeArrival(entry.ReadFrom, arrived)
                ? Task.FromResult(kept)
                : BuildAndKeep(name, cacheKey, ceiling, build, value => (keepsEmpty || !IsEmptyResult(value)) && isWorthKeeping(value)),
            cancellationToken);

        var derived = _cache.TryGet<DerivedEntry<T>>(cacheKey, out var cached) && cached is not null
            ? cached
            : await Built().ConfigureAwait(false);

        // A build this call joined may have begun before a change made before the call arrived, and would answer it with the model from
        // before that change (FDW-10477). The build made now begins after it.
        if (derived.IsSuccess && derived.Value is { } joined && ChangedBeforeArrival(joined.ReadFrom, arrived))
            derived = await Built().ConfigureAwait(false);

        if (!derived.IsSuccess || derived.Value is not { } entry)
            return derived.ToNewResult<T>();

        // Whoever asked, whether it was handed a kept value, joined a build in flight or ran the build, is
        // depending on the reads that built it, and a build it is part of has to be dropped by them too.
        RecordForDerivedBuild([.. entry.ReadFrom.Keys]);

        return GenericResult<T>.Success(entry.Value);
    }

    // Whether a tag the build read was written after its read began, with that build begun before this call arrived. A write after the call arrived counts too,
    // which costs one more build and never an older answer.
    private bool ChangedBeforeArrival(IReadOnlyDictionary<string, long> readFrom, long arrived)
        => readFrom.Any(read => read.Value < arrived && _cache!.ChangedSince(read.Key, read.Value));

    // Records, in the derived-value build running on this async flow if there is one, the tags a read is cached
    // under and the cache's clock as the read begins: the build is not kept when one of them is invalidated after
    // the read under it began (FDW-4782). A scope exists only while the cache is on.
    private void RecordForDerivedBuild(IReadOnlyList<string> tags)
    {
        if (_derivedScope.Value is { } building)
            building.Note(tags, _cache!.Now());
    }

    private async Task<IGenericResult<DerivedEntry<T>>> BuildAndKeep<T>(
        string name,
        string cacheKey,
        TimeSpan ceiling,
        Func<Task<IGenericResult<T>>> build,
        Func<T, bool> isWorthKeeping)
    {
        // A scope of this build's own on this async flow, and the flow's previous one put back afterwards. The
        // reads the build makes are recorded in it, including those of tasks it starts; reads by other requests
        // are on other flows, and a build this one is inside keeps its own scope.
        var outer = _derivedScope.Value;
        var scope = new DerivedScope();
        _derivedScope.Value = scope;

        IGenericResult<T> built;
        try
        {
            built = await build().ConfigureAwait(false);
        }
        finally
        {
            _derivedScope.Value = outer;
        }

        if (!built.IsSuccess || built.Value is not { } value)
            return built.ToNewResult<DerivedEntry<T>>();

        var readFrom = scope.ReadFrom();
        var entry = new DerivedEntry<T>(value, readFrom);
        var result = GenericResult<DerivedEntry<T>>.Success(entry);

        // Kept only when something could drop it: a build that read nothing through this gateway has no
        // write that would ever invalidate what it produced.
        if (entry.ReadFrom.Count == 0)
        {
            ConfigurationGatewayLog.DerivedNotKept(
                _logger, name, "the build read nothing through this gateway, so no write could drop it");
            return result;
        }

        if (!isWorthKeeping(value))
        {
            ConfigurationGatewayLog.DerivedNotKept(_logger, name, "the value describes nothing worth remembering");
            return result;
        }

        // The same duration a read is kept for: the default, capped by what the connection type permits.
        _ = _cache!.Set(cacheKey, result, readFrom, ceiling < CachePolicy.DefaultDuration ? ceiling : CachePolicy.DefaultDuration);
        return result;
    }



    /// <inheritdoc/>
    public void InvalidateCachedResults(DataStoreTarget target)
    {
        Invalidated([CacheKeyBuilder.TagFor(target)]);
    }

    private bool CacheEnabled => _cache is not null && _options is not null && _options.EnableCache;

    // The one place a change to configuration this gateway reaches is acted on: published to the other processes
    // (whether or not this one keeps a cache, since theirs may), and dropped from this process's cache (FDW-4782).
    private void Invalidated(IReadOnlyList<string> tags)
    {
        _publisher?.Publish(tags);

        if (CacheEnabled)
            _cache!.InvalidateByTags(tags);
    }

    // A command that is not a query and succeeded has changed what it targets: every entry tagged with it is dropped,
    // here and in the other processes. Every write overload comes through here, generic or not.
    private void ApplyWriteOutcome(IDataCommand command, DataStoreTarget target, IGenericResult result)
    {
        if (command is IQueryCommand || !result.IsSuccess)
            return;

        Invalidated(CacheKeyBuilder.GetInvalidationTags(command, target));
    }

    private void KeepRead<T>(
        IDataCommand command,
        IGenericResult<T> result,
        string cacheKey,
        IReadOnlyList<string> readTags,
        TimeSpan cacheCeiling,
        bool keepsEmpty,
        long readFrom)
    {
        if (!result.IsSuccess)
            return;

        // A read that found nothing is kept like any other: a tenant with no value of its own for a setting, or an owner
        // with no rows of a kind, is the answer until a write to a table the read reads drops it, here and in the other
        // processes (FDW-4782). The host's setting can turn that off (FDW-9956), and the caller's session context decides too: the
        // deny principal, which a request reads as before its own context is set, sees nothing that says what the request's caller
        // will see, so its empty answer is not kept.
        if (keepsEmpty || !IsEmptyResult(result.Value))
        {
            _ = _cache!.Set(
                cacheKey,
                result,
                readTags,
                CachePolicy.GetDuration(command, cacheCeiling),
                readFrom);
        }
    }

    // Only a collection-shaped result (an IEnumerable<T> query result, not a single row or a scalar) can be empty.
    private static bool IsEmptyResult(object? value)
        => value is IEnumerable enumerable and not string && !enumerable.Cast<object?>().Any();

    private async Task<IGenericResult<T>> ExecuteCore<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken)
    {
        var resolved = await ResolveTarget(target, cancellationToken).ConfigureAwait(false);
        if (!resolved.IsSuccess)
            return resolved.ToNewResult<T>();

        var (container, connection) = resolved.Value;
        if (PrivilegedReads.Refusal(command, target.Container, container.Schema, _authenticationContextAccessor?.Current, _options?.PrivilegedReadPermission, _logger) is { } privilegedRefusal)
            return GenericResult<T>.Failure(privilegedRefusal);

        return await RunOnContainer(target, ct => connection.Execute<T>(command, container, ct), cancellationToken).ConfigureAwait(false);
    }

    // The connection this gateway reaches its stores by, and the container a target names in its schema: what every
    // command run here needs first, a data command and a vectorized one alike.
    private async Task<IGenericResult<(IDataContainer Container, IDataConnection Connection)>> ResolveTarget(
        DataStoreTarget target, CancellationToken cancellationToken)
    {
        ConfigurationGatewayLog.ExecuteEntry(_logger, target.DataStore, target.Path, target.Container);

        if (string.IsNullOrWhiteSpace(target.DataStore))
        {
            return GenericResult<(IDataContainer, IDataConnection)>.Failure(
                ConfigurationGatewayLog.ExecuteFailed(_logger, target.Container,
                    "DataStoreTarget.DataStore is required"));
        }

        var connectionResult = await BuildConnection(cancellationToken).ConfigureAwait(false);
        if (!connectionResult.IsSuccess || connectionResult.Value is null)
            return connectionResult.ToNewResult<(IDataContainer, IDataConnection)>();

        var containerResult = ResolveContainerResult(target);

        if (!containerResult.IsSuccess)
        {
            ConfigurationGatewayLog.ExecuteFailed(_logger, target.Container,
                containerResult.FailureReason().Message);

            return containerResult.ToNewResult<(IDataContainer, IDataConnection)>();
        }

        if (containerResult.Value is null)
        {
            return GenericResult<(IDataContainer, IDataConnection)>.Failure(
                ConfigurationGatewayLog.ExecuteFailed(_logger, target.Container,
                    "Container could not be resolved from the configuration schema"));
        }

        return GenericResult<(IDataContainer, IDataConnection)>.Success((containerResult.Value, connectionResult.Value));
    }

    // Runs one command's work on the container: its exit logged, and a throw returned as a failure.
    private async Task<IGenericResult<T>> RunOnContainer<T>(
        DataStoreTarget target, Func<CancellationToken, Task<IGenericResult<T>>> run, CancellationToken cancellationToken)
    {
        try
        {
            var mainResult = await run(cancellationToken).ConfigureAwait(false);
            ConfigurationGatewayLog.ExecuteExit(_logger, target.Container, mainResult.IsSuccess);
            return mainResult;
        }
        catch (Exception ex)
        {
            return GenericResult<T>.Failure(
                ConfigurationGatewayLog.ExecuteException(_logger, ex, target.Container));
        }
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<DatabaseGenerationReading>> DatabaseGeneration(CancellationToken cancellationToken = default)
    {
        var connectionResult = await BuildConnection(cancellationToken).ConfigureAwait(false);
        if (!connectionResult.IsSuccess || connectionResult.Value is null)
            return connectionResult.ToNewResult<DatabaseGenerationReading>();

        if (connectionResult.Value is not IDatabaseGenerationConnection generationConnection)
            return GenericResult<DatabaseGenerationReading>.Success(DatabaseGenerationReading.CannotTell);

        try
        {
            var generation = await generationConnection.DatabaseGeneration(cancellationToken).ConfigureAwait(false);
            return generation.IsSuccess && generation.Value is { } told
                ? GenericResult<DatabaseGenerationReading>.Success(DatabaseGenerationReading.Of(told))
                : generation.ToNewResult<DatabaseGenerationReading>();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return GenericResult<DatabaseGenerationReading>.Failure(
                ConfigurationGatewayLog.GenerationNotRead(_logger, ConnectionName, ex.Message));
        }
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IRecordSource<DataRecord>>> OpenRecordSource(
        IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.Container, _logger);
        if (outsideUnit.IsFailure) return outsideUnit.ToNewResult<IRecordSource<DataRecord>>();

        if (string.IsNullOrWhiteSpace(target.DataStore))
        {
            return GenericResult<IRecordSource<DataRecord>>.Failure(
                ConfigurationGatewayLog.ExecuteFailed(_logger, target.Container, "DataStoreTarget.DataStore is required"));
        }

        var connectionResult = await BuildConnection(cancellationToken).ConfigureAwait(false);
        if (!connectionResult.IsSuccess || connectionResult.Value is null)
            return connectionResult.ToNewResult<IRecordSource<DataRecord>>();

        var containerResult = ResolveContainerResult(target);
        if (!containerResult.IsSuccess || containerResult.Value is null)
        {
            return GenericResult<IRecordSource<DataRecord>>.Failure(
                ConfigurationGatewayLog.ExecuteFailed(_logger, target.Container,
                    containerResult.NoValueReason().Message));
        }

        var container = containerResult.Value;
        var connection = connectionResult.Value;

        // The same choice every gateway makes (FDW-4911): a cursor, keyset pages by the declared primary key, or a refusal.
        try
        {
            return await StableRead.OpenContainer(
                command,
                container,
                connection,
                (page, ct) => connection.Execute<IEnumerable<Dictionary<string, object?>>>(page, container, ct),
                $"container '{container.Name}' of data store '{target.DataStore}'",
                _logger,
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return GenericResult<IRecordSource<DataRecord>>.Failure(
                ConfigurationGatewayLog.ExecuteException(_logger, ex, target.Container));
        }
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IEnumerable<object>>> Execute(
        IDataCommand command, DataStoreTarget target, Type rowType, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.Container, _logger);
        if (outsideUnit.IsFailure) return outsideUnit.ToNewResult<IEnumerable<object>>();

        if (string.IsNullOrWhiteSpace(target.DataStore))
        {
            return GenericResult<IEnumerable<object>>.Failure(
                ConfigurationGatewayLog.ExecuteFailed(_logger, target.Container, "DataStoreTarget.DataStore is required"));
        }

        if (command is not IQueryCommand query)
        {
            var written = await ReadRows(command, target, rowType, cancellationToken).ConfigureAwait(false);
            ApplyWriteOutcome(command, target, written);
            return written;
        }

        if (!CacheEnabled || _cache is not { } cache)
            return await ReadRows(command, target, rowType, cancellationToken).ConfigureAwait(false);

        // The typed-list child read a configuration aggregate makes once per owner row: cached like every other
        // read here, under the caller's partition, and dropped by a write to ANY container the read touches.
        var tags = RowTags(query, target);
        if (!tags.IsSuccess || tags.Value is not { } rowTags)
            return tags.ToNewResult<IEnumerable<object>>();

        // Recorded before the cache is asked, for the reason given on the typed read: a cached answer is a read too.
        RecordForDerivedBuild(rowTags);

        var prepared = await PrepareCaller(cancellationToken).ConfigureAwait(false);
        if (prepared.IsFailure)
            return prepared.ToNewResult<IEnumerable<object>>();

        var key = CacheKeyFor(command, target, string.Concat(rowType.FullName, ":rows"));
        if (!key.IsSuccess)
            return key.ToNewResult<IEnumerable<object>>();

        var cacheKey = key.Value.Key;
        if (cache.TryGet<IEnumerable<object>>(cacheKey, out var cached) && cached is not null)
        {
            ConfigurationGatewayLog.CachedRead(_logger, target.DataStore, target.Path, target.Container);
            return cached;
        }

        return await cache.Coalesce(
            cacheKey,
            async () =>
            {
                // The clock before the read, for the reason given on the typed read (FDW-4782).
                var readFrom = cache.Now();
                var read = await ReadRows(command, target, rowType, cancellationToken).ConfigureAwait(false);

                // Empty is kept as the typed read keeps it (see KeepRead): an owner with no children of a kind is a fact about
                // an owner that was just read, and a write to the child table drops it.
                if (read.IsSuccess && (key.Value.KeepsEmpty || !IsEmptyResult(read.Value)))
                {
                    _ = cache.Set(cacheKey, read, rowTags, CachePolicy.GetDuration(command, key.Value.Ceiling), readFrom);
                }

                return read;
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<IGenericResult<IEnumerable<object>>> ReadRows(
        IDataCommand command, DataStoreTarget target, Type rowType, CancellationToken cancellationToken)
    {
        var connectionResult = await BuildConnection(cancellationToken).ConfigureAwait(false);
        if (!connectionResult.IsSuccess || connectionResult.Value is null)
            return connectionResult.ToNewResult<IEnumerable<object>>();

        var containerResult = ResolveContainerResult(target);
        if (!containerResult.IsSuccess || containerResult.Value is null)
        {
            return GenericResult<IEnumerable<object>>.Failure(
                ConfigurationGatewayLog.ExecuteFailed(_logger, target.Container,
                    containerResult.NoValueReason().Message));
        }

        var container = containerResult.Value;

        try
        {
            return await connectionResult.Value.Execute(command, container, rowType, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return GenericResult<IEnumerable<object>>.Failure(
                ConfigurationGatewayLog.ExecuteException(_logger, ex, target.Container));
        }
    }

    // Everything a child read reads is something whose write must drop its entry: the child's own container,
    // and each container it joins to (the owner row, and above it the domain row, decide which children are
    // current). A container the schema does not declare cannot be tagged, so the read fails rather than being
    // kept under a tag nothing will ever drop.
    private IGenericResult<IReadOnlyList<string>> RowTags(IQueryCommand command, DataStoreTarget target)
    {
        var tags = new List<string>(CacheKeyBuilder.GetInvalidationTags(command, target));

        // Every other container the read looks at: a write to any of them changes what it answers, whether it joins that container or only tests its rows (FDW-8143).
        foreach (var container in OtherContainerReads.All(command.Filter, command.Joins))
        {
            var held = TagsOf(target.DataStore, container);
            if (held.Count == 0)
                return GenericResult<IReadOnlyList<string>>.Failure(ConfigurationGatewayLog.ExecuteFailed(
                    _logger, target.Container, $"Container '{container}', which the query also reads, is not declared in data store '{target.DataStore}'"));

            tags.AddRange(held);
        }

        return GenericResult<IReadOnlyList<string>>.Success(tags);
    }

    // The invalidation tags of the containers of this name: each one's path and its name. Two paths may hold a container of one name (FDW-8880), and a query that
    // states the name alone reads whichever the command resolves, so a write to any of them drops its entry; none held is an empty list.
    private List<string> TagsOf(string dataStoreName, string containerName)
    {
        var tags = new List<string>();
        foreach (var store in _dataStores.Value.Where(store => string.Equals(store.Name, dataStoreName, StringComparison.OrdinalIgnoreCase)))
        {
            tags.AddRange(store.Paths
                .SelectMany(path => path.Containers)
                .Where(container => string.Equals(container.Name, containerName, StringComparison.Ordinal))
                .Select(container => string.Concat(container.Parent.Name, ".", container.Name)));
        }

        return tags;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Execute(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
    {
        // A claim holds rows only inside a unit of work, whose commands run on its own transaction and never come here (FDW-9626).
        var outsideUnit = QueryClaims.OutsideUnit(command, target.Container, _logger);
        if (outsideUnit.IsFailure) return outsideUnit;

        if (string.IsNullOrWhiteSpace(target.DataStore))
        {
            return GenericResult.Failure(
                ConfigurationGatewayLog.ExecuteFailed(_logger, target.Container, "DataStoreTarget.DataStore is required"));
        }

        var connectionResult = await BuildConnection(cancellationToken).ConfigureAwait(false);
        if (!connectionResult.IsSuccess || connectionResult.Value is null)
            return connectionResult;

        var connection = connectionResult.Value;

        var containerResult = ResolveContainerResult(target);
        if (!containerResult.IsSuccess || containerResult.Value is null)
        {
            return GenericResult.Failure(
                ConfigurationGatewayLog.ExecuteFailed(_logger, target.Container,
                    containerResult.NoValueReason().Message));
        }

        var container = containerResult.Value;

        IGenericResult result;
        try
        {
            result = await connection.Execute(command, container, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return GenericResult.Failure(
                ConfigurationGatewayLog.ExecuteException(_logger, ex, target.Container));
        }

        ApplyWriteOutcome(command, target, result);
        return result;
    }

    /// <inheritdoc/>
    public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(GenericResult<T>.Failure(
            ConfigurationGatewayLog.DataSetTargetNotSupported(_logger, target.DataSet)));
    }

    /// <inheritdoc/>
    /// <remarks>Refused as <see cref="Execute{T}(IDataCommand, DataSetTarget, CancellationToken)"/> refuses: configuration has no data sets.</remarks>
    public Task<IGenericResult<IRecordSource<DataRecord>>> OpenRecordSource(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(GenericResult<IRecordSource<DataRecord>>.Failure(
            ConfigurationGatewayLog.DataSetTargetNotSupported(_logger, target.DataSet)));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Only this gateway's own connection is opened: any other name is refused, and so is a command for another declared store, whose
    /// container this gateway could resolve but would run on the wrong connection. A commit drops the kept reads of the tables written,
    /// here and in the other processes, as a write outside a transaction does (FDW-10424).
    /// </remarks>
    public async Task<IGenericResult<IDataGatewayTransaction>> BeginTransaction(
        string connectionName,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(connectionName, ConnectionName, StringComparison.OrdinalIgnoreCase))
        {
            return GenericResult<IDataGatewayTransaction>.Failure(
                ConfigurationGatewayLog.TransactionOnAnotherConnection(_logger, ConnectionName, connectionName));
        }

        var connectionResult = await BuildConnection(cancellationToken).ConfigureAwait(false);
        if (!connectionResult.IsSuccess || connectionResult.Value is null)
            return connectionResult.ToNewResult<IDataGatewayTransaction>();

        if (connectionResult.Value is not ITransactionalDataConnection transactional)
        {
            return GenericResult<IDataGatewayTransaction>.Failure(
                DataGatewayLogger.TransactionNotSupported(_logger, connectionName));
        }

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
            (_, target, _) => Task.FromResult(ResolveContainerResult(target)),
            _logger,
            Invalidated);

        return GenericResult<IDataGatewayTransaction>.Success(scope);
    }

    // =========================================================================
    // Connection building
    // =========================================================================

    private IGenericResult<IConnectionType> ResolveConnectionType()
    {
        for (var i = 0; i < _schema.Connections.Count; i++)
        {
            if (!string.Equals(_schema.Connections[i].Name, ConnectionName, StringComparison.OrdinalIgnoreCase))
                continue;

            if (string.IsNullOrWhiteSpace(_schema.Connections[i].Implementation))
            {
                return GenericResult<IConnectionType>.Failure(
                    DataGatewayCacheLog.CachePartitionUnavailable(
                        _logger, ConnectionName, "the connection names no implementation"));
            }

            if (ReferenceEquals(ConnectionTypes.ByName(_schema.Connections[i].Implementation), ConnectionTypes.NotFound))
            {
                return GenericResult<IConnectionType>.Failure(
                    DataGatewayCacheLog.CachePartitionUnavailable(
                        _logger,
                        ConnectionName,
                        $"connection type '{_schema.Connections[i].Implementation}' is not registered"));
            }

            return GenericResult<IConnectionType>.Success(
                ConnectionTypes.ByName(_schema.Connections[i].Implementation));
        }

        return GenericResult<IConnectionType>.Failure(
            DataGatewayCacheLog.CachePartitionUnavailable(
                _logger, ConnectionName, "the connection is not declared in configurationSchema.json"));
    }

    private async Task<IGenericResult<IDataConnection>> BuildConnection(CancellationToken cancellationToken)
    {
        ConfigurationGatewayLog.BuildConnectionEntry(_logger, ConnectionName);

        var prepared = await PrepareCaller(cancellationToken).ConfigureAwait(false);
        if (prepared.IsFailure)
            return prepared.ToNewResult<IDataConnection>();

        IConnectionImplementationConfiguration? configDbEntry = null;

        for (var i = 0; i < _schema.Connections.Count; i++)
        {
            if (string.Equals(_schema.Connections[i].Name, ConnectionName, StringComparison.OrdinalIgnoreCase))
            {
                configDbEntry = _schema.Connections[i];
                break;
            }
        }

        if (configDbEntry is null)
        {
            return GenericResult<IDataConnection>.Failure(
                ConfigurationGatewayLog.ConnectionNotFound(_logger, ConnectionName));
        }

        var factoryResult = await _connectionProvider
            .Create(configDbEntry, cancellationToken)
            .ConfigureAwait(false);
        if (!factoryResult.IsSuccess || factoryResult.Value is null)
        {
            var reason = factoryResult.CurrentMessage?.ToString() ?? string.Empty;
            return GenericResult<IDataConnection>.Failure(
                ConfigurationGatewayLog.ConnectionCreationFailed(_logger, ConnectionName, reason));
        }

        if (factoryResult.Value is not IDataConnection dataConnection)
        {
            return GenericResult<IDataConnection>.Failure(
                ConfigurationGatewayLog.ConnectionCreationFailed(
                    _logger,
                    ConnectionName,
                    $"factory returned {factoryResult.Value.GetType().Name} which does not implement IDataConnection"));
        }

        ConfigurationGatewayLog.BuildConnectionExit(_logger, ConnectionName, success: true);
        return GenericResult<IDataConnection>.Success(dataConnection);
    }

    // =========================================================================
    // Tree building — per-store builder (replaces BuildFromSchema/BuildTree/BuildStore/
    // BuildPath/BuildContainer/ResolveKeys/BuildKeyFields/MakeReferencingKeysLazy)
    // =========================================================================

    // Builds the tree of every store the host declares, once, schema only (no connection, secret, file or HTTP). A declared store is the host's own
    // statement, so one that does not build is a failure and never a smaller tree: every store that fails adds its own coded messages to the result, in one pass,
    // each carrying the refusal of the builder that stopped (the container named) (FDW-6433).
    internal static IGenericResult<IReadOnlyList<IDataStore>> BuildFromSchema(
        ConfigurationSchema schema,
        ILogger logger)
    {
        if (schema.DataStores.Count == 0)
        {
            ConfigurationGatewayLog.SchemaEmpty(logger);
            return GenericResult<IReadOnlyList<IDataStore>>.Success([]);
        }

        var builtStores = new List<IDataStore>(schema.DataStores.Count);
        var refusals = new List<IGenericMessage>();
        var totalContainers = 0;

        foreach (var storeCfg in schema.DataStores)
        {
            var built = BuildStore(storeCfg, logger);
            if (built.IsFailure || built.Value is not { } store)
            {
                foreach (var failure in built.FailureMessages())
                    refusals.Add(failure.Message);

                continue;
            }

            builtStores.Add(store);
            for (var i = 0; i < store.Paths.Count; i++)
                totalContainers += store.Paths[i].Containers.Count;
        }

        if (refusals.Count > 0)
            return GenericResult<IReadOnlyList<IDataStore>>.Failure(refusals);

        ConfigurationGatewayLog.TreeBuiltFromSchema(logger, builtStores.Count, totalContainers);
        return GenericResult<IReadOnlyList<IDataStore>>.Success(builtStores);
    }

    // The tree of a gateway made by a direct `new`: a declared store that does not build stops the first read with its coded messages, never an empty or partial
    // list (FDW-6433). The better shape, a Create that answers a result in place of the constructor, is later.
    private static IReadOnlyList<IDataStore> DeclaredTree(ConfigurationSchema schema, ILogger logger)
    {
        var tree = BuildFromSchema(schema, logger);
        if (tree.IsSuccess && tree.Value is { } stores)
            return stores;

        throw new InvalidOperationException(
            string.Join(" | ", tree.FailureMessages().Select(failure => string.Concat(failure.Message.Code, ": ", failure.Message.Message))));
    }

    // One declared store. A failure carries a message of this gateway that names the store, then the builder's own failure messages (the container and the
    // reason), so the host that stops prints each with its code.
    private static IGenericResult<IDataStore> BuildStore(DataStoreImplementationConfiguration storeCfg, ILogger logger)
    {
        var storeType = string.IsNullOrEmpty(storeCfg.Implementation)
            ? null
            : DataStoreTypes.All().FirstOrDefault(t =>
                string.Equals(t.Name, storeCfg.Implementation, StringComparison.OrdinalIgnoreCase));

        if (storeType is null)
        {
            return GenericResult<IDataStore>.Failure(
                ConfigurationGatewayProviderLog.DeclaredStoreImplementationNotRegistered(logger, storeCfg.Name, storeCfg.Implementation));
        }

        var builder = storeType.SupplyBuilder(logger);

        var configureResult = builder.Configure(storeCfg);
        if (!configureResult.IsSuccess)
        {
            return StoreRefused(
                ConfigurationGatewayProviderLog.DeclaredStoreNotConfigured(logger, storeCfg.Name, configureResult.CurrentMessage ?? string.Empty),
                configureResult);
        }

        // Every store this gateway builds is one the host declared in configurationSchema.json; it carries that fact
        // so the main data gateway can refuse requests over it (FDW-1068).
        builder.DeclareByHost();

#pragma warning disable VSTHRD002
        var buildResult = builder.Build().GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
        if (!buildResult.IsSuccess || buildResult.Value is null)
        {
            return StoreRefused(
                ConfigurationGatewayProviderLog.DeclaredStoreNotBuilt(logger, storeCfg.Name, buildResult.CurrentMessage ?? string.Empty),
                buildResult);
        }

        return GenericResult<IDataStore>.Success(buildResult.Value);
    }

    // The message of this gateway that names the store, then each failure message the builder's own result carries.
    private static IGenericResult<IDataStore> StoreRefused(IGenericMessage naming, IGenericResult builderResult)
    {
        var messages = new List<IGenericMessage> { naming };
        foreach (var failure in builderResult.FailureMessages())
            messages.Add(failure.Message);

        return GenericResult<IDataStore>.Failure(messages);
    }

    // =========================================================================
    // Container resolution
    // =========================================================================

    private IGenericResult<IDataContainer> ResolveContainerResult(DataStoreTarget target)
    {
        if (string.IsNullOrWhiteSpace(target.Container))
            return GenericResult<IDataContainer>.Failure(ConfigurationGatewayLog.ResolveContainerEmpty(_logger));

        var stores = _dataStores.Value;
        var dataStoreName = target.DataStore;

        IDataStore? store = null;
        for (var i = 0; i < stores.Count; i++)
        {
            if (string.Equals(stores[i].Name, dataStoreName, StringComparison.OrdinalIgnoreCase))
            {
                store = stores[i];
                break;
            }
        }

        if (store is null)
        {
            return GenericResult<IDataContainer>.Failure(ConfigurationGatewayLog.ResolveContainerStoreNotFound(
                _logger, dataStoreName, stores.Count, string.Join(", ", stores.Select(s => $"'{s.Name}'"))));
        }

        if (!string.IsNullOrWhiteSpace(target.Path))
        {
            var pathResult = store.Path(target.Path);
            if (!pathResult.IsSuccess)
                return pathResult.ToNewResult<IDataContainer>();

            return pathResult.Value!.Container(target.Container);
        }

        return ResolveByName(store, target.Container);
    }

    // No path is stated, so the name alone must find one container: a name that two paths hold is not answered with the first of them (FDW-8880).
    private IGenericResult<IDataContainer> ResolveByName(IDataStore store, string containerName)
    {
        var holders = new List<IDataContainer>();
        for (var i = 0; i < store.Paths.Count; i++)
        {
            var candidateResult = store.Paths[i].Container(containerName);
            if (candidateResult.IsSuccess && candidateResult.Value is not null)
                holders.Add(candidateResult.Value);
        }

        if (holders.Count > 1)
        {
            return GenericResult<IDataContainer>.Failure(ConfigurationGatewayLog.ResolveContainerInSeveralPaths(
                _logger, containerName, store.Name, string.Join(", ", holders.Select(holder => holder.Parent.Name))));
        }

        return holders.Count == 1
            ? GenericResult<IDataContainer>.Success(holders[0])
            : GenericResult<IDataContainer>.Failure(
                ConfigurationGatewayLog.ResolveContainerNotFoundInAnyPath(_logger, containerName, store.Name));
    }

    // Why these are explicit and refuse: a data gateway routes a command to a connection using an
    // address the caller supplies alongside it. IGenericService's command surface carries no address,
    // so there is no honest answer -- it fails loud rather than guessing a store.
    string IPlatformService.Id => "ConfigurationGateway";

    string IPlatformService.ServiceType => "DataGateway";

    bool IPlatformService.IsAvailable => true;

    Task<IGenericResult<T>> IGenericService.Execute<T>(IGenericCommand command, CancellationToken cancellationToken)
        => Task.FromResult(GenericResult<T>.Failure(
            DataGatewayProviderLog.CommandCarriesNoAddress(_logger)));

    Task<IGenericResult> IGenericService.Execute(IGenericCommand command, CancellationToken cancellationToken)
        => Task.FromResult<IGenericResult>(GenericResult.Failure(
            DataGatewayProviderLog.CommandCarriesNoAddress(_logger)));

}
