using Fdw.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Builders;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// Resolves DataStores as the canonical navigable <see cref="IDataNode"/> tree, from a configuration
/// source and a per-transport builder selector only.
/// </summary>
/// <remarks>
/// Why: this is the PURE counterpart to <c>Fdw.Services.Data.DataStoreProvider</c> — it has no
/// dependency on <c>IDataConnectionProvider</c> or <c>IConfigurationGateway</c> (both excluded from
/// <c>Fdw.Data.DataNodes</c>), so it never merges in ConfigurationDb's own gateway-owned DataStores and
/// never resolves connections directly. Config reads go through the abstract
/// <see cref="IDomainConfigurationProvider{TImplementationConfiguration}"/> and transport dispatch through
/// <see cref="IDataStoreBuilderSelector"/> — both supplied by the caller, which CAN reference the
/// excluded packages. Each store is built once by its selected <c>IDataStoreBuilder</c> from the
/// cascaded <c>IDataStoreImplementationConfiguration</c> (Paths → Containers → Fields); path and container lookups
/// dot-walk the built tree, mirroring <c>DataStoreProvider</c>'s instance members minus the gateway
/// shortcut branches.
/// </remarks>
public sealed class ConfiguredDataStoreProvider : IDataStoreProvider
{
    private readonly ILogger<ConfiguredDataStoreProvider> _logger;
    private readonly IDomainConfigurationProvider<IDataStoreImplementationConfiguration> _configurationProvider;
    private readonly IDataStoreBuilderSelector _builderSelector;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConfiguredDataStoreProvider"/> class.
    /// </summary>
    /// <param name="logger">Logger for provider diagnostics.</param>
    /// <param name="configurationProvider">The DataStore configuration source.</param>
    /// <param name="builderSelector">Selects the per-transport <see cref="IDataStoreBuilder"/> for a resolved configuration.</param>
    public ConfiguredDataStoreProvider(
        ILogger<ConfiguredDataStoreProvider>? logger,
        IDomainConfigurationProvider<IDataStoreImplementationConfiguration> configurationProvider,
        IDataStoreBuilderSelector builderSelector)
    {
        _logger = logger ?? NullLogger<ConfiguredDataStoreProvider>.Instance;
        _configurationProvider = configurationProvider;
        _builderSelector = builderSelector;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The store's own row, read at the record level (no paths, containers or fields) and without its description, so a store of any size costs one statement. This core
    /// provider merges in no host-declared store, so what it answers is never declared by the host.
    /// </remarks>
    public async Task<IGenericResult<DataStoreReference>> GetReference(string name, CancellationToken cancellationToken = default)
    {
        ConfiguredDataStoreProviderLog.TraceGetByNameEntry(_logger, name);
        if (string.IsNullOrWhiteSpace(name))
            return GenericResult<DataStoreReference>.Failure(ConfiguredDataStoreProviderLog.StoreNameRequired(_logger));

        var cfgResult = await _configurationProvider.Get(name, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);

        // As Get(name) does (FDW-4281): a read that failed for a reason other than the row being absent is not "no such store", and a caller
        // that asks whether a store is the host's (the ETL gateway's guard) must not read a broken lookup as a negative answer.
        if (cfgResult.IsFailure && !FailureCategory.IsMissing(cfgResult))
            return cfgResult.ToNewResult<DataStoreReference>();

        if (!cfgResult.IsSuccess || cfgResult.Value is null)
            return GenericResult<DataStoreReference>.Failure(ConfiguredDataStoreProviderLog.StoreNotFound(_logger, name));

        return GenericResult<DataStoreReference>.Success(new DataStoreReference(cfgResult.Value.Name, cfgResult.Value.ConnectionId, false));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IDataStore>> Get(string name, CancellationToken cancellationToken = default)
    {
        ConfiguredDataStoreProviderLog.TraceGetByNameEntry(_logger, name);
        if (string.IsNullOrWhiteSpace(name))
            return GenericResult<IDataStore>.Failure(ConfiguredDataStoreProviderLog.StoreNameRequired(_logger));

        var cfgResult = await _configurationProvider.Get(name, cancellationToken).ConfigureAwait(false);

        // A read that failed for a reason other than the row being absent is not "no such store": answering StoreNotFound would let a
        // caller that asks whether a store is the host's (the ETL gateway's guard) read a broken lookup as a negative answer (FDW-4281).
        if (cfgResult.IsFailure && !FailureCategory.IsMissing(cfgResult))
            return cfgResult.ToNewResult<IDataStore>();

        if (!cfgResult.IsSuccess || cfgResult.Value is null)
            return GenericResult<IDataStore>.Failure(ConfiguredDataStoreProviderLog.StoreNotFound(_logger, name));

        var siblings = await SiblingConfigurations(cfgResult.Value, null, cancellationToken).ConfigureAwait(false);
        if (siblings.IsFailure)
            return siblings.ToNewResult<IDataStore>();

        var buildResult = await BuildStore(cfgResult.Value, siblings.Value!, cancellationToken).ConfigureAwait(false);
        if (buildResult.IsSuccess)
            ConfiguredDataStoreProviderLog.StoreBuilt(_logger, name, cfgResult.Value.GetType().Name);
        return buildResult;
    }

    /// <summary>Resolves the name of the store whose row has the given Id.</summary>
    /// <remarks>
    /// The one place the lookup by Id decides what a read that did not give a name means, for this provider and for the host's provider that
    /// resolves a store by Id through it (FDW-5875). A read that failed for a reason other than the row being absent is passed up as it is, as
    /// <see cref="Get(string, CancellationToken)"/> does (FDW-4281): a dependency that is down, a transient failure, a denial or a timeout is
    /// not "no such store". Only a row that is not there is StoreByIdNotFound, and a row that is there with no name is its own configuration
    /// fault, StoreRowHasNoName.
    /// </remarks>
    /// <param name="configurationProvider">The provider the store's row is read through.</param>
    /// <param name="id">The store's durable Id.</param>
    /// <param name="logger">The logger the failures are written to.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The store's name, or the failure of the read, the missing row or the unusable row.</returns>
    public static async Task<IGenericResult<string>> NameOf(
        IDomainConfigurationProvider<IDataStoreImplementationConfiguration> configurationProvider,
        Guid id,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        ConfiguredDataStoreProviderLog.TraceGetByIdEntry(logger, id);
        var cfgResult = await configurationProvider
            .Get(id, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken)
            .ConfigureAwait(false);

        if (cfgResult.IsFailure && !FailureCategory.IsMissing(cfgResult))
            return cfgResult.ToNewResult<string>();

        if (!cfgResult.IsSuccess || cfgResult.Value is null)
            return GenericResult<string>.Failure(ConfiguredDataStoreProviderLog.StoreByIdNotFound(logger, id));

        if (string.IsNullOrWhiteSpace(cfgResult.Value.Name))
            return GenericResult<string>.Failure(ConfiguredDataStoreProviderLog.StoreRowHasNoName(logger, id));

        return GenericResult<string>.Success(cfgResult.Value.Name);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IDataStore>> Get(Guid id, CancellationToken cancellationToken = default)
    {
        var name = await NameOf(_configurationProvider, id, _logger, cancellationToken).ConfigureAwait(false);
        if (name.IsFailure || name.Value is not { } storeName)
            return name.ToNewResult<IDataStore>();

        return await Get(storeName, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<IDataStore>>> Get(CancellationToken cancellationToken = default)
    {
        ConfiguredDataStoreProviderLog.TraceGetAllEntry(_logger);
        var configResult = await _configurationProvider.Get(cancellationToken).ConfigureAwait(false);
        if (!configResult.IsSuccess)
            return GenericResult<IReadOnlyList<IDataStore>>.Failure(ConfiguredDataStoreProviderLog.LoadAllFailed(_logger));

        var shallowConfigs = configResult.Value ?? [];
        var stores = new List<IDataStore>(shallowConfigs.Count);

        // Every store is composed before any is built: a store is built with the others of its connection (FDW-9967), and they are these.
        var composedConfigs = new List<IDataStoreImplementationConfiguration>(shallowConfigs.Count);
        foreach (var shallowCfg in shallowConfigs)
        {
            if (string.IsNullOrWhiteSpace(shallowCfg.Name))
                continue;

            // A store that cannot be read fails the load: listed without its containers it would be a wrong model, and the load is kept (FDW-10477).
            // One deleted since the list was read is no longer a store (FDW-10105). By Id: a caller can see two stores of one name (FDW-10875).
            var composed = await _configurationProvider.Get(shallowCfg.Id, cancellationToken).ConfigureAwait(false);
            if (composed.IsFailure && !FailureCategory.IsMissing(composed))
            {
                return GenericResult
                    .Caused(composed, ConfiguredDataStoreProviderLog.StoreUnreadableInLoad(_logger, shallowCfg.Name, composed.FailureReason().Message))
                    .ToNewResult<IReadOnlyList<IDataStore>>();
            }

            if (!composed.IsSuccess || composed.Value is null)
            {
                ConfiguredDataStoreProviderLog.StoreSkippedInLoad(_logger, shallowCfg.Name);
                continue;
            }

            composedConfigs.Add(composed.Value);
        }

        foreach (var shallowCfg in composedConfigs)
        {
            var buildResult = await BuildStore(shallowCfg, composedConfigs, cancellationToken).ConfigureAwait(false);
            if (buildResult.IsSuccess && buildResult.Value is not null)
            {
                stores.Add(buildResult.Value);
            }
            else
            {
                ConfiguredDataStoreProviderLog.StoreSkippedInLoad(_logger, shallowCfg.Name);
            }
        }

        // A load its caller cancelled part way has stores left out, and must not be answered or kept.
        cancellationToken.ThrowIfCancellationRequested();

        ConfiguredDataStoreProviderLog.AllStoresRetrieved(_logger, stores.Count);
        return GenericResult<IReadOnlyList<IDataStore>>.Success(stores);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IDataNodePath>> Get(string dataStoreName, string pathName, CancellationToken cancellationToken = default)
    {
        ConfiguredDataStoreProviderLog.TraceGetPathEntry(_logger, dataStoreName, pathName);
        var storeResult = await Get(dataStoreName, cancellationToken).ConfigureAwait(false);
        if (!storeResult.IsSuccess || storeResult.Value is null)
            return storeResult.ToNewResult<IDataNodePath>();

        return storeResult.Value.Path(pathName);
    }

    /// <inheritdoc/>
    public Task<IGenericResult<IDataContainer>> Get(string dataStoreName, string pathName, string containerName, CancellationToken cancellationToken = default)
        => Get(dataStoreName, pathName, containerName, [], cancellationToken);

    /// <inheritdoc/>
    /// <remarks>
    /// Reads the named containers, then the containers their keys refer to, each with its fields, keys and key fields in a statement per table (FDW-4254), and builds
    /// those only. The reads are a command's, so no node of the built container carries a description. A container name is unique within its path, not within the store (FDW-8880): the containers of the name are read from every path and built each under its own path, and the container returned is the one of the path stated.
    /// </remarks>
    public async Task<IGenericResult<IDataContainer>> Get(
        string dataStoreName, string pathName, string containerName, IReadOnlyCollection<string> joinedContainers, CancellationToken cancellationToken = default)
    {
        ConfiguredDataStoreProviderLog.TraceGetContainerEntry(_logger, dataStoreName, pathName, containerName);
        if (string.IsNullOrWhiteSpace(dataStoreName))
            return GenericResult<IDataContainer>.Failure(ConfiguredDataStoreProviderLog.StoreNameRequired(_logger));

        var named = new[] { containerName }.Concat(joinedContainers).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal).ToList();
        var slice = await ReadSlice(dataStoreName, named, cancellationToken).ConfigureAwait(false);
        if (slice.IsFailure)
            return slice.ToNewResult<IDataContainer>();

        // The other stores of the connection are read for what this store's slice cannot answer: the containers the command also reads, which may be theirs, and the
        // containers its keys reference that it does not hold (FDW-9967).
        var beyond = joinedContainers.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal).ToList();
        var unheldKeys = UnheldReferences(slice.Value!, named);
        IReadOnlyList<IDataStoreImplementationConfiguration> siblings = [];
        if (beyond.Count > 0 || unheldKeys.Count > 0)
        {
            var read = await SiblingConfigurations(slice.Value!, new SliceNarrowing(beyond, unheldKeys), cancellationToken).ConfigureAwait(false);
            if (read.IsFailure)
                return read.ToNewResult<IDataContainer>();

            siblings = read.Value!;
        }

        var built = await BuildSlice(slice.Value!, named, siblings, cancellationToken).ConfigureAwait(false);
        if (built.IsFailure || built.Value is null)
            return built.ToNewResult<IDataContainer>();

        var path = built.Value.Path(pathName);
        if (path.IsFailure || path.Value is null)
            return path.ToNewResult<IDataContainer>();

        return path.Value.Container(containerName);
    }

    // The ids of the keys the named containers' foreign keys reference and no container of the slice holds (FDW-9984): the key says the container, so nothing else is stated.
    // Why the named containers only: the build resolves the keys of those alone (DeclareSlice). A container that is in the slice because one of them references it is not followed further, or
    // one container of a chain would read every other store of the connection for a key nobody resolves.
    private static List<string> UnheldReferences(IDataStoreImplementationConfiguration slice, IReadOnlyCollection<string> named)
    {
        var containers = slice.Paths.SelectMany(path => path.Containers).ToList();
        var held = containers.SelectMany(container => container.Keys).Select(key => key.Id).ToHashSet();
        return [.. containers
            .Where(container => named.Contains(container.Name, StringComparer.OrdinalIgnoreCase))
            .SelectMany(container => container.Keys)
            .Select(key => key.ReferencedKeyId)
            .OfType<Guid>()
            .Where(id => !held.Contains(id))
            .Distinct()
            .Select(id => id.ToString())];
    }

    // What a read of a store's containers narrows to: the containers of these names, and the containers that hold the keys of these ids (FDW-9984).
    private sealed record SliceNarrowing(IReadOnlyList<string> Names, IReadOnlyList<string> KeyIds);

    // The other configured stores of a store's connection, read as the caller, so one the caller cannot see is not among them (FDW-9967): whole when no names are given,
    // else each with the containers of those names, and only the stores that hold one. A store that states no connection has none. They are read for their keys, without
    // descriptions, so a description of one store that cannot be read does not fail the others of its connection (FDW-10803).
    private async Task<IGenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>> SiblingConfigurations(
        IDataStoreImplementationConfiguration store, SliceNarrowing? narrowing, CancellationToken cancellationToken)
    {
        if (store.ConnectionId is not { } connectionId)
            return GenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>.Success([]);

        // The rows filter on the connection alone, so they are read as records and without descriptions.
        var rows = await _configurationProvider
            .Get(ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken)
            .ConfigureAwait(false);
        if (rows.IsFailure)
            return rows.ToNewResult<IReadOnlyList<IDataStoreImplementationConfiguration>>();

        var siblings = new List<IDataStoreImplementationConfiguration>();
        foreach (var row in rows.Value!.Where(row => row.ConnectionId == connectionId && !string.Equals(row.Name, store.Name, StringComparison.OrdinalIgnoreCase)))
        {
            var read = narrowing is null
                ? await _configurationProvider.Get(row.Id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)
                : await ReadNarrowed(row, narrowing, cancellationToken).ConfigureAwait(false);
            // A store deleted since the list was read is no longer one of the connection's (FDW-10105). Any other failure is not "gone" and stops the read (FDW-4281).
            if (read.IsFailure && !FailureCategory.IsMissing(read))
                return read.ToNewResult<IReadOnlyList<IDataStoreImplementationConfiguration>>();

            if (!read.IsSuccess || read.Value is null)
            {
                ConfiguredDataStoreProviderLog.ConnectionStoreGone(_logger, row.Name, connectionId, store.Name);
                continue;
            }

            if (narrowing is null || read.Value.Paths.Any(path => path.Containers.Count > 0))
                siblings.Add(read.Value);
        }

        ConfiguredDataStoreProviderLog.ConnectionStoresRead(_logger, store.Name, connectionId, siblings.Count);
        return GenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>.Success(siblings);
    }

    /// <summary>
    /// Builds one container from a store configuration the caller holds (FDW-7988): a table a pipeline run looked up because it is not recorded, added to the
    /// store's own read for that run only. It is built by the store's own builder, as a recorded container is, so its types, keys and commands are the same.
    /// </summary>
    /// <param name="slice">The store, read for the caller, with the container added to its path; nothing in it is written anywhere.</param>
    /// <param name="pathName">The path, by name.</param>
    /// <param name="containerName">The container.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The container, or the builder's failure.</returns>
    public async Task<IGenericResult<IDataContainer>> BuildContainer(
        IDataStoreImplementationConfiguration slice, string pathName, string containerName, CancellationToken cancellationToken = default)
    {
        var built = await BuildSlice(slice, [containerName], [], cancellationToken).ConfigureAwait(false);
        if (built.IsFailure || built.Value is null)
            return built.ToNewResult<IDataContainer>();

        var path = built.Value.Path(pathName);
        if (path.IsFailure || path.Value is null)
            return path.ToNewResult<IDataContainer>();

        return path.Value.Container(containerName);
    }

    // The store as configuration, holding the named containers and the containers their keys refer to, and no other (FDW-4328).
    private async Task<IGenericResult<IDataStoreImplementationConfiguration>> ReadSlice(
        string dataStoreName, IReadOnlyList<string> named, CancellationToken cancellationToken)
    {
        var first = await Read(dataStoreName, Named(named), cancellationToken).ConfigureAwait(false);
        if (first.IsFailure)
            return first;

        var referenced = UnheldReferences(first.Value!, named);
        if (referenced.Count == 0)
            return first;

        var second = await Read(dataStoreName, Holding(referenced), cancellationToken).ConfigureAwait(false);
        if (second.IsFailure)
            return second;

        Merge(first.Value!, second.Value!);
        return first;
    }

    // The listed store with the containers of the names and the containers that hold the keys of the ids, composed under it: two reads, put together.
    private async Task<IGenericResult<IDataStoreImplementationConfiguration>> ReadNarrowed(
        IDataStoreImplementationConfiguration row, SliceNarrowing narrowing, CancellationToken cancellationToken)
    {
        var read = narrowing.Names.Count > 0
            ? await Read(row, Named(narrowing.Names), cancellationToken).ConfigureAwait(false)
            : await Read(row, Holding(narrowing.KeyIds), cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || narrowing.Names.Count == 0 || narrowing.KeyIds.Count == 0)
            return read;

        var holding = await Read(row, Holding(narrowing.KeyIds), cancellationToken).ConfigureAwait(false);
        if (holding.IsFailure)
            return holding;

        Merge(read.Value!, holding.Value!);
        return read;
    }

    // Puts the containers of one read into another read of the same store, each under the path it has there.
    private static void Merge(IDataStoreImplementationConfiguration into, IDataStoreImplementationConfiguration from)
    {
        foreach (var path in from.Paths.Where(p => p.Containers.Count > 0))
        {
            var held = into.Paths.FirstOrDefault(p => string.Equals(p.Name, path.Name, StringComparison.Ordinal));
            if (held is null)
            {
                into.Paths.Add(path);
                continue;
            }

            held.Containers.AddRange(path.Containers.Where(container => !held.Containers.Exists(have => have.Id == container.Id)));
        }
    }

    // Only the containers of these names (in any path): a read narrowed on the container's name.
    private static ChildNarrowing Named(IReadOnlyList<string> names) => new(typeof(DataContainerConfiguration), "Name", names);

    // Only the containers that hold a key of these ids (in any path): a read narrowed on the id of a key the container holds.
    private static ChildNarrowing Holding(IReadOnlyList<string> keyIds)
        => new(typeof(DataContainerConfiguration), "Id", keyIds, typeof(DataContainerKeyConfiguration));

    private async Task<IGenericResult<IDataStoreImplementationConfiguration>> Read(
        string dataStoreName, ChildNarrowing narrowing, CancellationToken cancellationToken)
        => Found(
            await _configurationProvider
                .Get(dataStoreName, ConfigurationLevels.WholeAggregate, narrowing, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken)
                .ConfigureAwait(false),
            dataStoreName);

    // A listed store, read by its Id: a caller can see two stores of one name (FDW-10875).
    private async Task<IGenericResult<IDataStoreImplementationConfiguration>> Read(
        IDataStoreImplementationConfiguration row, ChildNarrowing narrowing, CancellationToken cancellationToken)
        => Found(
            await _configurationProvider
                .Get(row.Id, ConfigurationLevels.WholeAggregate, narrowing, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken)
                .ConfigureAwait(false),
            row.Name);

    // The store a read answered, or why there is none.
    private IGenericResult<IDataStoreImplementationConfiguration> Found(IGenericResult<IDataStoreImplementationConfiguration> cfgResult, string dataStoreName)
    {
        // As Get(name) does (FDW-4281): a read that failed for a reason other than the row being absent is not "no such store".
        if (cfgResult.IsFailure && !FailureCategory.IsMissing(cfgResult))
            return cfgResult;

        if (!cfgResult.IsSuccess || cfgResult.Value is null)
            return GenericResult<IDataStoreImplementationConfiguration>.Failure(ConfiguredDataStoreProviderLog.StoreNotFound(_logger, dataStoreName));

        return cfgResult;
    }

    private async Task<IGenericResult<IDataStore>> BuildSlice(
        IDataStoreImplementationConfiguration slice, IReadOnlyCollection<string> named, IReadOnlyList<IDataStoreImplementationConfiguration> siblings, CancellationToken cancellationToken)
    {
        var selectResult = _builderSelector.Select(slice, _logger);
        if (!selectResult.IsSuccess || selectResult.Value is null)
            return selectResult.ToNewResult<IDataStore>();

        var configureResult = selectResult.Value.Configure(slice);
        if (!configureResult.IsSuccess)
            return configureResult.ToNewResult<IDataStore>();

        selectResult.Value.DeclareSlice(named);
        DeclareSiblings(selectResult.Value, siblings);
        return await selectResult.Value.Build(cancellationToken).ConfigureAwait(false);
    }

    // A builder that does not assemble a store tree from the shared base (the abstract store's, which refuses) resolves nothing, so it is given no other stores.
    private static void DeclareSiblings(IDataStoreBuilder builder, IReadOnlyList<IDataStoreImplementationConfiguration> siblings)
    {
        if (builder is DataStoreBuilderBase shared)
            shared.DeclareSiblings(siblings);
    }

    private async Task<IGenericResult<IDataStore>> BuildStore(
        IDataStoreImplementationConfiguration storeCfg, IReadOnlyList<IDataStoreImplementationConfiguration> siblings, CancellationToken cancellationToken)
    {
        var selectResult = _builderSelector.Select(storeCfg, _logger);
        if (!selectResult.IsSuccess || selectResult.Value is null)
            return selectResult.ToNewResult<IDataStore>();

        var configureResult = selectResult.Value.Configure(storeCfg);
        if (!configureResult.IsSuccess)
            return configureResult.ToNewResult<IDataStore>();

        DeclareSiblings(selectResult.Value, siblings);
        return await selectResult.Value.Build(cancellationToken).ConfigureAwait(false);
    }
}
