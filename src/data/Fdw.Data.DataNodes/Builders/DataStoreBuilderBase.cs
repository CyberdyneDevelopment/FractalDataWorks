using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Conventions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Schema;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.DataNodes;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Builders;

/// <summary>
/// Shared base for the per-transport <see cref="IDataStoreBuilder"/>s. Owns the transport-agnostic
/// assembly of the uniform <see cref="IDataStore"/> tree (store → paths → containers → fields → keys)
/// from a nested <see cref="IDataStoreImplementationConfiguration"/>, including the FK-direct key resolution
/// (Addendum-B). Transport subclasses override only the two genuinely transport-specific steps:
/// <see cref="BuildField"/> and <see cref="BuildContainer"/>.
/// </summary>
/// <remarks>
/// <para>
/// Replaces the three duplicate tree builders (<c>DataStoreTreeBuilder</c>,
/// <c>ConfigurationGateway.BuildFromSchema</c>, <c>DataStoreProvider.BuildCfgTierContainer</c>) and
/// the never-called <c>DataStoreTypeBase.Build</c>. Containers are built complete and synchronous —
/// fields are child nodes set at construction (no async <c>GetFields</c>, no materialization).
/// </para>
/// <para>
/// FK-direct key resolution: a foreign key states the key it references by <c>ReferencedKeyId</c> and by nothing else (FDW-9984). The builder follows the id to the referenced container's key → that key's first key field → its local field, and uses that as
/// the FK's <c>ReferencedField</c>. A container is addressed by its path and its name (<see cref="ContainerAddress"/>), because two paths may each hold one of the same
/// name; a name that two paths hold, with no key id, refuses the build. No hardcoded <c>"Id"</c>, no tree-walking guesser, every step
/// returns <see cref="Result{T}"/> (never a <c>Try*</c>/bool/nullable).
/// </para>
/// <para>
/// Cross-reference ordering: container nodes are immutable, but a foreign key must carry the
/// referenced container node and a parent must carry its inbound referencing bindings — circular by
/// nature. The builder therefore builds nodes in two waves: wave A builds bare nodes (no keys, no
/// referencing) into a (path, name)→node map; wave B builds the final nodes whose keys resolve
/// <c>ReferencedContainer</c> against the wave-A map and whose <c>ReferencingKeys</c> use the
/// wave-B-resolved inbound index. There is no lazy/async on the node — both waves are synchronous.
/// </para>
/// </remarks>
public abstract class DataStoreBuilderBase : IDataStoreBuilder
{
    private readonly ILogger<DataStoreBuilderBase> _logger;
    private IDataStoreImplementationConfiguration? _config;
    private bool _declaredByHost;
    private HashSet<string>? _slice;
    private IReadOnlyList<IDataStoreImplementationConfiguration> _siblings = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="DataStoreBuilderBase"/> class.
    /// </summary>
    /// <param name="logger">Logger for build diagnostics. Defaults to a null logger.</param>
    protected DataStoreBuilderBase(ILogger<DataStoreBuilderBase>? logger = null)
    {
        _logger = logger ?? NullLogger<DataStoreBuilderBase>.Instance;
    }

    /// <summary>Gets the logger used by this builder and its subclasses.</summary>
    protected ILogger<DataStoreBuilderBase> Logger => _logger;

    /// <inheritdoc />
    public void DeclareByHost() => _declaredByHost = true;

    /// <inheritdoc />
    public void DeclareSlice(IReadOnlyCollection<string> containerNames)
    {
        _slice = new HashSet<string>(containerNames, StringComparer.Ordinal);
    }

    /// <summary>
    /// Gives the build the other data stores of the store's connection (FDW-9967), as configuration: a foreign key that references no container of the store being built is
    /// resolved among theirs, a whole build lists their keys that reference its containers, and the built store gives them as its <see cref="ISiblingDataStores.Siblings"/>.
    /// </summary>
    /// <param name="siblings">The stores, each with the paths and containers read for this build. One that does not state the same connection as the store being built is not used.</param>
    public void DeclareSiblings(IReadOnlyList<IDataStoreImplementationConfiguration> siblings) => _siblings = siblings;

    /// <inheritdoc />
    [ReturnsResultCodes(61571)]
    public Result Configure(IGenericConfiguration storeConfig)
    {
        if (storeConfig is not IDataStoreImplementationConfiguration cfg)
        {
            return Failure.From(DataStoreLoaderLog<DataStoreBuilderBase>.BuilderConfigureWrongType(_logger, storeConfig.GetType().Name));
        }

        _config = cfg;
        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ConventionOverride(MaxCyclomaticComplexity = 20, MaxMethodLines = 110)]
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Task<Result<IDataStore>> Build(CancellationToken cancellationToken = default)
    {
        if (_config is null)
        {
            return Task.FromResult<Result<IDataStore>>(Failure.From(DataStoreLoaderLog<DataStoreBuilderBase>.BuilderNotConfigured(_logger)));
        }

        var cfg = _config;
        DataStoreLoaderLog<DataStoreBuilderBase>.BuildEntry(_logger, cfg.Name, cfg.Paths.Count);

        var validation = ValidateStore(cfg);
        if (!validation.IsSuccess)
            return Task.FromResult(validation.PassUp<IDataStore>());

        // Pass 1: build the field list per container and index the containers by path and name so the FK resolution can follow a key to the referenced container
        // config + fields. A name alone is not an address: two paths may each hold a container of one name (FDW-8880).
        var built = new Dictionary<ContainerAddress, BuiltContainer>();
        foreach (var pathCfg in cfg.Paths)
        {
            foreach (var containerCfg in pathCfg.Containers)
                built[new ContainerAddress(pathCfg.Name, containerCfg.Name)] = new BuiltContainer(containerCfg, pathCfg, BuildFields(containerCfg));
        }

        // An abstract store has a builder of its own that refuses (FDW-8723). A store a host declares in its schema states only its name and implementation and is linked
        // to its connection by that implementation, so it is built with no connection id (FDW-8771); a store configured at run time of a real type that states none is a
        // broken row and is refused. No empty id stands in for the missing one.
        if (cfg.ConnectionId is null && !_declaredByHost)
            return Task.FromResult((Result<IDataStore>)Failure.From(DataStoreLoaderLog<DataStoreBuilderBase>.StoreStatesNoConnection(_logger, cfg.Name, cfg.Implementation)));

        var store = new DataStore(cfg.Name, cfg.ConnectionId, [], _declaredByHost, cfg.Description, _logger);

        // Wave A: build bare container nodes (no keys, no referencing) so cross-references resolve to
        // a real node instance regardless of declaration order.
        var bareNodes = new Dictionary<ContainerAddress, IDataContainer>();
        foreach (var pathCfg in cfg.Paths)
        {
            var pathBackRef = new DataPath(pathCfg, store, _logger);
            foreach (var containerCfg in pathCfg.Containers)
            {
                var address = new ContainerAddress(pathCfg.Name, containerCfg.Name);
                var bc = built[address];
                bareNodes[address] = BuildContainer(
                    containerCfg, pathBackRef, bc.Fields, [],
                    Result<IReadOnlyList<ReferencingKeyBinding>>.Succeeded([]));
            }
        }

        var siblings = BuildSiblings(cfg);
        if (!siblings.HasSucceeded(out var siblingsValue) || siblingsValue is null)
            return Task.FromResult((Result<IDataStore>)siblings.PassUp<IDataStore>());

        var connection = new ConnectionReferences(new StoreInBuild(store, built, bareNodes), siblingsValue);
        store.SetSiblings([.. connection.Siblings.Select(sibling => sibling.Store)]);

        // Pass 2: resolve keys FK-direct against the wave-A nodes (ReferencedContainer = the bare node).
        // A slice resolves the keys of the containers it names and no others (FDW-4328).
        var keysResult = ResolveAllKeys(connection);
        if (!keysResult.HasSucceeded(out var keysValue))
            return Task.FromResult((Result<IDataStore>)keysResult.PassUp<IDataStore>());

        var keysByContainer = keysValue!;

        // Pass 3: inbound referencing-key index (which keys point AT each container). A slice does not hold the keys of the other containers, so it cannot
        // say which point at the ones it names; it says so, and does not guess.
        var referencingByContainer = _slice is null
            ? BuildReferencingIndex(connection, keysByContainer)
            : built.Keys.Where(address => _slice.Contains(address.Name)).ToDictionary(
                address => address,
                address => (Result<IReadOnlyList<ReferencingKeyBinding>>)Failure.From(DataStoreLoaderLog<DataStoreBuilderBase>.ReferencingKeysNotResolved(_logger, address.Name)));

        // Wave B: build the final nodes carrying keys + referencing, wired under real parent paths.
        var builtPaths = new List<IDataNodePath>(cfg.Paths.Count);
        foreach (var pathCfg in cfg.Paths)
        {
            var path = new DataPath(pathCfg, store, _logger);
            var finalContainers = new List<IDataContainer>(pathCfg.Containers.Count);
            foreach (var containerCfg in pathCfg.Containers.Where(c => _slice is null || _slice.Contains(c.Name)))
            {
                var address = new ContainerAddress(pathCfg.Name, containerCfg.Name);
                var bc = built[address];
                var referencing = referencingByContainer.TryGetValue(address, out var r)
                    ? r
                    : Result<IReadOnlyList<ReferencingKeyBinding>>.Succeeded([]);
                finalContainers.Add(BuildContainer(
                    containerCfg, path, bc.Fields, keysByContainer[address], referencing));
            }
            path.SetContainers(finalContainers);
            builtPaths.Add(path);
        }

        store.SetPaths(builtPaths);

        var containerCount = 0;
        for (var i = 0; i < builtPaths.Count; i++)
            containerCount += builtPaths[i].Containers.Count;

        DataStoreLoaderLog<DataStoreBuilderBase>.StoreBuilt(_logger, cfg.Name, builtPaths.Count, containerCount);
        DataStoreLoaderLog<DataStoreBuilderBase>.BuildExit(_logger, cfg.Name, builtPaths.Count, containerCount);

        return Task.FromResult(Result<IDataStore>.Succeeded(store));
    }

    // The other stores of the connection as nodes with bare containers, in name order: what a foreign key can reference there and what a statement can read there (FDW-9967).
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<List<StoreInBuild>> BuildSiblings(IDataStoreImplementationConfiguration cfg)
    {
        var result = new List<StoreInBuild>();
        foreach (var sibling in _siblings
            .Where(other => cfg.ConnectionId is not null && other.ConnectionId == cfg.ConnectionId && !string.Equals(other.Name, cfg.Name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(other => other.Name, StringComparer.Ordinal))
        {
            var validation = ValidateStore(sibling);
            if (!validation.IsSuccess)
                return validation.PassUp<List<StoreInBuild>>();

            var store = new DataStore(sibling.Name, sibling.ConnectionId, [], false, sibling.Description, _logger);
            var built = new Dictionary<ContainerAddress, BuiltContainer>();
            var bare = new Dictionary<ContainerAddress, IDataContainer>();
            var paths = new List<IDataNodePath>(sibling.Paths.Count);
            foreach (var pathCfg in sibling.Paths)
            {
                var path = new DataPath(pathCfg, store, _logger);
                var containers = new List<IDataContainer>(pathCfg.Containers.Count);
                foreach (var containerCfg in pathCfg.Containers)
                {
                    var address = new ContainerAddress(pathCfg.Name, containerCfg.Name);
                    built[address] = new BuiltContainer(containerCfg, pathCfg, BuildFields(containerCfg));
                    bare[address] = BuildContainer(
                        containerCfg, path, built[address].Fields, [], Result<IReadOnlyList<ReferencingKeyBinding>>.Succeeded([]));
                    containers.Add(bare[address]);
                }

                path.SetContainers(containers);
                paths.Add(path);
            }

            store.SetPaths(paths);
            result.Add(new StoreInBuild(store, built, bare));
        }

        return Result<List<StoreInBuild>>.Succeeded(result);
    }

    // Each path states its physical value, the address of its containers; the path's name is never used in its place (FDW-9471).
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result ValidateStore(IDataStoreImplementationConfiguration config)
    {
        var unaddressed = config.Paths.FindAll(path => string.IsNullOrWhiteSpace(path.PathValue));
        if (unaddressed.Count > 0)
        {
            return Failure.From(DataStoreLoaderLog<DataStoreBuilderBase>.PathsStateNoPhysicalValue(
                _logger, config.Name, string.Join(", ", unaddressed.Select(path => path.Name))));
        }

        return ValidateConfiguration(config);
    }

    // -------------------------------------------------------------------------
    // Transport-specific seams
    // -------------------------------------------------------------------------

    /// <summary>
    /// Validation hook invoked at the start of <see cref="Build"/> with the store configuration in hand.
    /// The base returns success; a transport subclass overrides it to reject a configuration it cannot
    /// build. This is the fail-loud seam for the void-returning <see cref="BuildContainer"/> step (which
    /// cannot itself return a result) — e.g. the FileSystem builder fails here when a container's format
    /// is not file-addressable, rather than composing a bare, extension-less file path.
    /// </summary>
    /// <param name="config">The store configuration seeded via <see cref="Configure"/>.</param>
    /// <returns>Success to proceed with the build; a failure to reject it (Build returns that failure).</returns>
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual Result ValidateConfiguration(IDataStoreImplementationConfiguration config) => Result.Succeeded();

    /// <summary>
    /// Builds one field node for this transport from its configuration.
    /// </summary>
    /// <param name="fieldCfg">The field configuration row.</param>
    /// <returns>The transport-specific <see cref="IDataField"/> child node.</returns>
    /// <remarks>
    /// Default builds a transport-agnostic <see cref="DataField"/>, which also implements
    /// <see cref="IField"/> so <c>container.Schema</c> works uniformly across every transport.
    /// Override only when the transport has a real native-type system to resolve, the way
    /// MsSqlDataStoreBuilder does (precision/scale/collation, identity/computed detection).
    /// </remarks>
    protected virtual IDataField BuildField(DataContainerFieldConfiguration fieldCfg)
        => new DataField(fieldCfg.Name, fieldCfg.Description, explicitType: null, fieldCfg.Ordinal, fieldCfg.IsNullable,
            DatumTypes.ById(fieldCfg.DatumTypeId), fieldCfg.DataType, fieldCfg.MaxLength);

    /// <summary>
    /// The physical value of a container's path: the schema, folder or request path its containers are addressed at.
    /// </summary>
    /// <param name="parent">The path node given to <see cref="BuildContainer"/>.</param>
    /// <returns>The path's <c>PathValue</c>.</returns>
    protected static string PhysicalPathOf(IDataNodePath parent) => ((DataPath)parent).PathValue;

    /// <summary>
    /// Builds one container node for this transport from its configuration, with its fields, keys,
    /// and referencing keys fully resolved.
    /// </summary>
    /// <param name="containerCfg">The container configuration row.</param>
    /// <param name="parent">The tree-navigation parent path node.</param>
    /// <param name="fields">The already-built field child nodes (ordered by ordinal).</param>
    /// <param name="keys">The already-resolved keys for this container.</param>
    /// <param name="referencingKeys">The inbound FK references to this container.</param>
    /// <returns>The transport-specific <see cref="IDataContainer"/>.</returns>
    protected abstract IDataContainer BuildContainer(
        DataContainerConfiguration containerCfg,
        IDataNodePath parent,
        IReadOnlyList<IDataField> fields,
        IReadOnlyList<IContainerKey> keys,
        Result<IReadOnlyList<ReferencingKeyBinding>> referencingKeys);

    // -------------------------------------------------------------------------
    // Fields
    // -------------------------------------------------------------------------

    private List<IDataField> BuildFields(DataContainerConfiguration containerCfg)
    {
        var ordered = containerCfg.Fields.OrderBy(f => f.Ordinal).ToList();
        var result = new List<IDataField>(ordered.Count);
        foreach (var fieldCfg in ordered)
            result.Add(BuildField(fieldCfg));
        return result;
    }

    // -------------------------------------------------------------------------
    // FK-direct key resolution (Addendum-B)
    // -------------------------------------------------------------------------

    // The keys of every container the build resolves keys for: all of them, or those a slice names (FDW-4328). A key whose referenced container two paths share
    // by name and that states no key id is refused for the whole build, with the paths (FDW-8880).
    [ReturnsResultCodes(31025, 41063, 91010)]
    private Result<Dictionary<ContainerAddress, IReadOnlyList<IContainerKey>>> ResolveAllKeys(ConnectionReferences connection)
    {
        var keysByContainer = new Dictionary<ContainerAddress, IReadOnlyList<IContainerKey>>();
        foreach (var (address, bc) in connection.Own.Built.Where(entry => _slice is null || _slice.Contains(entry.Key.Name)))
        {
            var keys = ResolveKeys(address, bc, connection);
            if (!keys.HasSucceeded(out var keysValue))
                return keys.PassUp<Dictionary<ContainerAddress, IReadOnlyList<IContainerKey>>>();

            keysByContainer[address] = keysValue!;
        }

        return Result<Dictionary<ContainerAddress, IReadOnlyList<IContainerKey>>>.Succeeded(keysByContainer);
    }

    [ReturnsResultCodes(31025, 41063, 91010)]
    private Result<IReadOnlyList<IContainerKey>> ResolveKeys(ContainerAddress address, BuiltContainer owner, ConnectionReferences connection)
    {
        if (owner.Config.Keys.Count == 0)
            return Result<IReadOnlyList<IContainerKey>>.Succeeded([]);

        var localFieldsByName = IndexFields(owner.Fields);
        var result = new List<IContainerKey>(owner.Config.Keys.Count);

        foreach (var keyCfg in owner.Config.Keys)
        {
            if (!KeyTypeResolved(keyCfg, owner))
                continue;

            var referenced = ReferencedContainer(address, keyCfg, connection);
            if (!referenced.HasSucceeded(out var referencedValue))
                return referenced.PassUp<IReadOnlyList<IContainerKey>>();

            result.Add(Key(keyCfg, owner, localFieldsByName, referencedValue!));
        }

        return Result<IReadOnlyList<IContainerKey>>.Succeeded(result);
    }

    // Whether the key's stated type is one that is known; one that is not is logged and the key is left out.
    private bool KeyTypeResolved(DataContainerKeyConfiguration keyCfg, BuiltContainer owner)
    {
        if (!string.IsNullOrEmpty(keyCfg.TypeId) && !ReferenceEquals(KeyTypes.ByName(keyCfg.TypeId), KeyTypes.NotFound))
            return true;

        DataStoreLoaderLog<DataStoreBuilderBase>.KeyTypeUnresolved(_logger, keyCfg.TypeId ?? string.Empty, keyCfg.Name, owner.Config.Name);
        return false;
    }

    // One key node of a container, for a key whose type KeyTypeResolved accepted.
    private ContainerKey Key(
        DataContainerKeyConfiguration keyCfg,
        BuiltContainer owner,
        Dictionary<string, IDataField> localFieldsByName,
        ResolvedReference referenced)
        => new(
            keyName: keyCfg.Name,
            description: keyCfg.Description,
            keyType: (KeyTypeBase)KeyTypes.ByName(keyCfg.TypeId!),
            isPhysical: string.Equals(keyCfg.TypeId, "Physical", StringComparison.Ordinal) || string.Equals(keyCfg.TypeId, "PrimaryKey", StringComparison.Ordinal),
            isOwner: keyCfg.IsOwner,
            referencedContainer: referenced.Node,
            keyFields: BuildKeyFields(keyCfg, owner, localFieldsByName, referenced.Built));

    // The container a foreign key references, in the store being built or in another store of its connection (FDW-9967). The id of the referenced key finds the container
    // that holds it, and nothing else does (FDW-9984): a foreign key that states no id, or an id no store holds, refuses the build. A table the store being built holds
    // too is answered by its own container.
    [ReturnsResultCodes(31025, 41063)]
    private Result<ResolvedReference> ReferencedContainer(
        ContainerAddress owner,
        DataContainerKeyConfiguration keyCfg,
        ConnectionReferences connection)
    {
        if (!((KeyTypeBase)KeyTypes.ByName(keyCfg.TypeId!)).IsReference)
            return Result<ResolvedReference>.Succeeded(ResolvedReference.None);

        if (keyCfg.ReferencedKeyId is not { } referencedKeyId || referencedKeyId == Guid.Empty)
            return Failure.From(DataStoreLoaderLog<DataStoreBuilderBase>.BuilderForeignKeyStatesNoKeyId(_logger, keyCfg.Name, owner.Name));

        if (connection.Match(keyCfg, connection.Own) is not { } match)
            return Failure.From(DataStoreLoaderLog<DataStoreBuilderBase>.BuilderReferencedKeyNotHeld(_logger, keyCfg.Name, owner.Name, referencedKeyId));

        return Result<ResolvedReference>.Succeeded(new ResolvedReference(
            match.Built,
            connection.Own.Holds(match) is { } held ? connection.Own.Bare[held] : match.Store.Bare[match.Address]));
    }

    private List<IContainerKeyField> BuildKeyFields(
        DataContainerKeyConfiguration keyCfg,
        BuiltContainer owner,
        Dictionary<string, IDataField> localFieldsByName,
        BuiltContainer? referencedBuilt)
    {
        if (keyCfg.KeyFields.Count == 0)
            return [];

        var referencedFields = ResolveReferencedFields(keyCfg, owner.Config.Name, referencedBuilt);

        var result = new List<IContainerKeyField>(keyCfg.KeyFields.Count);
        var position = -1;
        foreach (var kfCfg in keyCfg.KeyFields.OrderBy(kf => kf.Ordinal))
        {
            position++;
            var fieldName = KeyFieldName(kfCfg, owner.Config);
            if (fieldName is null || !localFieldsByName.TryGetValue(fieldName, out var localField))
            {
                DataStoreLoaderLog<DataStoreBuilderBase>.BuilderKeyFieldNotFound(_logger, KeyFieldReference(kfCfg), keyCfg.Name, owner.Config.Name);
                continue;
            }

            // The key field at a position references the referenced key's field at that position: a composite foreign key pairs its
            // columns with the referenced key's columns in key order, and the stored key names only the referenced key (FDW-6309).
            result.Add(new ContainerKeyField(localField, position < referencedFields.Count ? referencedFields[position] : null, kfCfg.Ordinal));
        }

        return result;
    }

    // The field a key field names, read the way its row states it. A stored row cites its field by DataContainerFieldId and
    // carries no name; the schema JSON a host ships names the field and carries no id. Each row states one of the two, and
    // that one is what is resolved: a stated id that matches no field of the container is not read as its Name (FDW-3454).
    private static string? KeyFieldName(DataContainerKeyFieldConfiguration keyField, DataContainerConfiguration container)
        => keyField.DataContainerFieldId != Guid.Empty
            ? container.Fields.FirstOrDefault(field => field.Id == keyField.DataContainerFieldId)?.Name
            : keyField.Name;

    // What a key field states, for a log line: the id it cites, or the name it gives.
    private static string KeyFieldReference(DataContainerKeyFieldConfiguration keyField)
        => keyField.DataContainerFieldId != Guid.Empty ? keyField.DataContainerFieldId.ToString() : keyField.Name;

    // The key a foreign key references in its referenced container: the one whose id the key states (ReferencedKeyId).
    private static DataContainerKeyConfiguration? ReferencedKey(DataContainerKeyConfiguration keyCfg, DataContainerConfiguration container)
        => keyCfg.ReferencedKeyId is { } referencedKeyId ? container.Keys.FirstOrDefault(candidate => candidate.Id == referencedKeyId) : null;

    // The fields of the referenced key, in key order, each resolved to the referenced container's field of that name; a position the
    // referenced container has no field for stays null. Empty when the key references no container, or no key of it can be found.
    private List<IDataField?> ResolveReferencedFields(
        DataContainerKeyConfiguration keyCfg,
        string ownerContainerName,
        BuiltContainer? referencedBuilt)
    {
        if (referencedBuilt is null)
            return []; // none stated, or already logged in ReferencedContainer

        if (keyCfg.ReferencedKeyId is null)
            return [];

        var referencedKeyCfg = ReferencedKey(keyCfg, referencedBuilt.Config);

        if (referencedKeyCfg is null)
        {
            DataStoreLoaderLog<DataStoreBuilderBase>.BuilderReferencedKeyNotFound(
                _logger, keyCfg.Name, ownerContainerName, keyCfg.ReferencedKeyId.Value, referencedBuilt.Config.Name);
            return [];
        }

        var referencedFieldNames = referencedKeyCfg.KeyFields
            .OrderBy(kf => kf.Ordinal)
            .Select(kf => KeyFieldName(kf, referencedBuilt.Config))
            .Where(n => !string.IsNullOrEmpty(n))
            .ToList();

        if (referencedFieldNames.Count == 0)
        {
            DataStoreLoaderLog<DataStoreBuilderBase>.BuilderReferencedKeyHasNoField(
                _logger, keyCfg.Name, ownerContainerName, referencedKeyCfg.Name);
            return [];
        }

        var referencedFieldIndex = IndexFields(referencedBuilt.Fields);
        var resolved = new List<IDataField?>(referencedFieldNames.Count);
        foreach (var referencedFieldName in referencedFieldNames)
        {
            if (referencedFieldIndex.TryGetValue(referencedFieldName!, out var field))
            {
                DataStoreLoaderLog<DataStoreBuilderBase>.FkReferencedFieldResolved(_logger, keyCfg.Name, ownerContainerName, referencedFieldName!);
                resolved.Add(field);
            }
            else
            {
                resolved.Add(null);
            }
        }

        return resolved;
    }

    // -------------------------------------------------------------------------
    // Referencing-key index (inbound FKs per container)
    // -------------------------------------------------------------------------

    // Keyed by the referenced container's path and name: the node a key references is that container's (FDW-8880).
    // The keys of the other stores of the connection that reference a container of this one are listed with this store's own (FDW-9967).
    private Dictionary<ContainerAddress, Result<IReadOnlyList<ReferencingKeyBinding>>> BuildReferencingIndex(
        ConnectionReferences connection,
        Dictionary<ContainerAddress, IReadOnlyList<IContainerKey>> keysByContainer)
    {
        var inbound = new Dictionary<ContainerAddress, List<ReferencingKeyBinding>>();
        foreach (var address in connection.Own.Built.Keys)
            inbound[address] = [];

        foreach (var (childAddress, keys) in keysByContainer)
        {
            var childNode = connection.Own.Bare[childAddress];
            foreach (var key in keys)
            {
                var referenced = key.ReferencedContainer;
                if (referenced is null || !ReferenceEquals(referenced.Parent.Store, connection.Own.Store))
                    continue;

                if (inbound.TryGetValue(new ContainerAddress(referenced.Parent.Name, referenced.Name), out var bindings))
                    bindings.Add(new ReferencingKeyBinding(key, childNode));
            }
        }

        AddSiblingReferences(connection, inbound);

        var result = new Dictionary<ContainerAddress, Result<IReadOnlyList<ReferencingKeyBinding>>>();
        foreach (var (address, bindings) in inbound)
            result[address] = Result<IReadOnlyList<ReferencingKeyBinding>>.Succeeded(bindings);

        return result;
    }

    // Adds the foreign keys of the other stores' containers that reference a container of the store being built, once for each table and key however many stores hold the
    // child. A key is found by the id of the key it references (FDW-9984), so it points at one container or at none.
    private void AddSiblingReferences(ConnectionReferences connection, Dictionary<ContainerAddress, List<ReferencingKeyBinding>> inbound)
    {
        var added = new List<(BuiltContainer Child, string Key)>();
        foreach (var sibling in connection.Siblings)
        {
            foreach (var (childAddress, child) in sibling.Built)
            {
                if (connection.Own.Holds(new ReferenceMatch(sibling, childAddress)) is not null)
                    continue;

                foreach (var keyCfg in child.Config.Keys.Where(key => key.ReferencedKeyId is not null))
                {
                    if (connection.Match(keyCfg, sibling) is not { } match || connection.Own.Holds(match) is not { } target)
                        continue;

                    if (!KeyTypeResolved(keyCfg, child) || added.Exists(kept => StoreInBuild.SameTable(kept.Child, child) && string.Equals(kept.Key, keyCfg.Name, StringComparison.Ordinal)))
                        continue;

                    added.Add((child, keyCfg.Name));
                    inbound[target].Add(new ReferencingKeyBinding(
                        Key(keyCfg, child, IndexFields(child.Fields), new ResolvedReference(match.Built, connection.Own.Bare[target])),
                        sibling.Bare[childAddress]));
                }
            }
        }
    }

    private static Dictionary<string, IDataField> IndexFields(IReadOnlyList<IDataField> fields)
    {
        var index = new Dictionary<string, IDataField>(fields.Count, StringComparer.Ordinal);
        foreach (var f in fields)
            index[f.Name] = f;
        return index;
    }
}
