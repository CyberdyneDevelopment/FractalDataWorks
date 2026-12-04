using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Conventions;
using Fdw.Data.Abstractions;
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
/// FK-direct key resolution: a foreign key states the key it references by <c>ReferencedKeyId</c>, or a host's schema states it by <c>ReferencedContainerName</c> +
/// <c>ReferencedKeyName</c>. The builder follows the id (or the name) to the referenced container's key → that key's first key field → its local field, and uses that as
/// the FK's <c>ReferencedField</c>. A container is addressed by its path and its name (<see cref="ContainerAddress"/>), because two paths may each hold one of the same
/// name; a name that two paths hold, with no key id, refuses the build. No hardcoded <c>"Id"</c>, no tree-walking guesser, every step
/// returns <see cref="IGenericResult{T}"/> (never a <c>Try*</c>/bool/nullable).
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
    private readonly ILogger _logger;
    private IDataStoreImplementationConfiguration? _config;
    private bool _declaredByHost;
    private HashSet<string>? _slice;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataStoreBuilderBase"/> class.
    /// </summary>
    /// <param name="logger">Logger for build diagnostics. Defaults to a null logger.</param>
    protected DataStoreBuilderBase(ILogger? logger = null)
    {
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>Gets the logger used by this builder and its subclasses.</summary>
    protected ILogger Logger => _logger;

    /// <inheritdoc />
    public void DeclareByHost() => _declaredByHost = true;

    /// <inheritdoc />
    public void DeclareSlice(IReadOnlyCollection<string> containerNames)
    {
        _slice = new HashSet<string>(containerNames, StringComparer.Ordinal);
    }

    /// <inheritdoc />
    public IGenericResult Configure(IGenericConfiguration storeConfig)
    {
        if (storeConfig is not IDataStoreImplementationConfiguration cfg)
        {
            return GenericResult.Failure(
                DataStoreLoaderLog.BuilderConfigureWrongType(_logger, storeConfig.GetType().Name));
        }

        _config = cfg;
        return GenericResult.Success();
    }

    /// <inheritdoc />
    [ConventionOverride(MaxCyclomaticComplexity = 20, MaxMethodLines = 110)]
    public Task<IGenericResult<IDataStore>> Build(CancellationToken cancellationToken = default)
    {
        if (_config is null)
        {
            return Task.FromResult(GenericResult<IDataStore>.Failure(
                DataStoreLoaderLog.BuilderNotConfigured(_logger)));
        }

        var cfg = _config;
        DataStoreLoaderLog.BuildEntry(_logger, cfg.Name, cfg.Paths.Count);

        var validation = ValidateConfiguration(cfg);
        if (!validation.IsSuccess)
            return Task.FromResult(validation.ToNewResult<IDataStore>());

        // Pass 1: build the field list per container and index the containers by path and name so the FK resolution can follow a key to the referenced container
        // config + fields. A name alone is not an address: two paths may each hold a container of one name (FDW-8880).
        var built = new Dictionary<ContainerAddress, BuiltContainer>();
        foreach (var pathCfg in cfg.Paths)
        {
            foreach (var containerCfg in pathCfg.Containers)
                built[new ContainerAddress(pathCfg.Name, containerCfg.Name)] = new BuiltContainer(containerCfg, pathCfg, BuildFields(containerCfg));
        }

        var references = new ReferenceIndex(built);

        // An abstract store has a builder of its own that refuses (FDW-8723). A store a host declares in its schema states only its name and implementation and is linked
        // to its connection by that implementation, so it is built with no connection id (FDW-8771); a store configured at run time of a real type that states none is a
        // broken row and is refused. No empty id stands in for the missing one.
        if (cfg.ConnectionId is null && !_declaredByHost)
            return Task.FromResult(GenericResult<IDataStore>.Failure(DataStoreLoaderLog.StoreStatesNoConnection(_logger, cfg.Name, cfg.Implementation)));

        var store = new DataStore(cfg.Name, cfg.ConnectionId, [], _declaredByHost, cfg.Description, _logger);

        // Wave A: build bare container nodes (no keys, no referencing) so cross-references resolve to
        // a real node instance regardless of declaration order.
        var bareNodes = new Dictionary<ContainerAddress, IDataContainer>();
        foreach (var pathCfg in cfg.Paths)
        {
            var pathBackRef = new DataPath(pathCfg.Name, store, [], pathCfg.Description, _logger);
            foreach (var containerCfg in pathCfg.Containers)
            {
                var address = new ContainerAddress(pathCfg.Name, containerCfg.Name);
                var bc = built[address];
                bareNodes[address] = BuildContainer(
                    containerCfg, pathBackRef, bc.Fields, [],
                    GenericResult<IReadOnlyList<ReferencingKeyBinding>>.Success([]));
            }
        }

        // Pass 2: resolve keys FK-direct against the wave-A nodes (ReferencedContainer = the bare node).
        // A slice resolves the keys of the containers it names and no others (FDW-4328).
        var keysResult = ResolveAllKeys(built, references, bareNodes);
        if (!keysResult.IsSuccess)
            return Task.FromResult(keysResult.ToNewResult<IDataStore>());

        var keysByContainer = keysResult.Value!;

        // Pass 3: inbound referencing-key index (which keys point AT each container). A slice does not hold the keys of the other containers, so it cannot
        // say which point at the ones it names; it says so, and does not guess.
        var referencingByContainer = _slice is null
            ? BuildReferencingIndex(built, bareNodes, keysByContainer)
            : built.Keys.Where(address => _slice.Contains(address.Name)).ToDictionary(
                address => address,
                address => (IGenericResult<IReadOnlyList<ReferencingKeyBinding>>)GenericResult<IReadOnlyList<ReferencingKeyBinding>>.Failure(DataStoreLoaderLog.ReferencingKeysNotResolved(_logger, address.Name)));

        // Wave B: build the final nodes carrying keys + referencing, wired under real parent paths.
        var builtPaths = new List<IDataNodePath>(cfg.Paths.Count);
        foreach (var pathCfg in cfg.Paths)
        {
            var path = new DataPath(pathCfg.Name, store, [], pathCfg.Description, _logger);
            var finalContainers = new List<IDataContainer>(pathCfg.Containers.Count);
            foreach (var containerCfg in pathCfg.Containers.Where(c => _slice is null || _slice.Contains(c.Name)))
            {
                var address = new ContainerAddress(pathCfg.Name, containerCfg.Name);
                var bc = built[address];
                var referencing = referencingByContainer.TryGetValue(address, out var r)
                    ? r
                    : GenericResult<IReadOnlyList<ReferencingKeyBinding>>.Success([]);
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

        DataStoreLoaderLog.StoreBuilt(_logger, cfg.Name, builtPaths.Count, containerCount);
        DataStoreLoaderLog.BuildExit(_logger, cfg.Name, builtPaths.Count, containerCount);

        return Task.FromResult(GenericResult<IDataStore>.Success(store));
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
    protected virtual IGenericResult ValidateConfiguration(IDataStoreImplementationConfiguration config) => GenericResult.Success();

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
        IGenericResult<IReadOnlyList<ReferencingKeyBinding>> referencingKeys);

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
    private IGenericResult<Dictionary<ContainerAddress, IReadOnlyList<IContainerKey>>> ResolveAllKeys(
        Dictionary<ContainerAddress, BuiltContainer> built,
        ReferenceIndex references,
        Dictionary<ContainerAddress, IDataContainer> bareNodes)
    {
        var keysByContainer = new Dictionary<ContainerAddress, IReadOnlyList<IContainerKey>>();
        foreach (var (address, bc) in built.Where(entry => _slice is null || _slice.Contains(entry.Key.Name)))
        {
            var keys = ResolveKeys(address, bc, built, references, bareNodes);
            if (!keys.IsSuccess)
                return keys.ToNewResult<Dictionary<ContainerAddress, IReadOnlyList<IContainerKey>>>();

            keysByContainer[address] = keys.Value!;
        }

        return GenericResult<Dictionary<ContainerAddress, IReadOnlyList<IContainerKey>>>.Success(keysByContainer);
    }

    private IGenericResult<IReadOnlyList<IContainerKey>> ResolveKeys(
        ContainerAddress address,
        BuiltContainer owner,
        Dictionary<ContainerAddress, BuiltContainer> built,
        ReferenceIndex references,
        Dictionary<ContainerAddress, IDataContainer> bareNodes)
    {
        var keyCfgs = owner.Config.Keys;
        if (keyCfgs.Count == 0)
            return GenericResult<IReadOnlyList<IContainerKey>>.Success([]);

        var localFieldsByName = IndexFields(owner.Fields);
        var result = new List<IContainerKey>(keyCfgs.Count);

        foreach (var keyCfg in keyCfgs)
        {
            var keyType = string.IsNullOrEmpty(keyCfg.TypeId)
                ? KeyTypes.NotFound
                : KeyTypes.ByName(keyCfg.TypeId);

            if (ReferenceEquals(keyType, KeyTypes.NotFound))
            {
                DataStoreLoaderLog.KeyTypeUnresolved(_logger, keyCfg.TypeId ?? string.Empty, keyCfg.Name, owner.Config.Name);
                continue;
            }

            var referenced = ReferencedContainer(address, keyCfg, built, references, bareNodes);
            if (!referenced.IsSuccess)
                return referenced.ToNewResult<IReadOnlyList<IContainerKey>>();

            var keyFields = BuildKeyFields(keyCfg, owner, localFieldsByName, referenced.Value!.Built);

            var isPhysical = string.Equals(keyCfg.TypeId, "Physical", StringComparison.Ordinal)
                          || string.Equals(keyCfg.TypeId, "PrimaryKey", StringComparison.Ordinal);

            result.Add(new ContainerKey(
                keyName: keyCfg.Name,
                description: keyCfg.Description,
                keyType: (KeyTypeBase)keyType,
                isPhysical: isPhysical,
                isOwner: keyCfg.IsOwner,
                referencedContainer: referenced.Value.Node,
                keyFields: keyFields));
        }

        return GenericResult<IReadOnlyList<IContainerKey>>.Success(result);
    }

    // The container a foreign key references. The id of the referenced key finds the container that holds it; a name finds the container that carries it, and when two
    // paths carry it and the key states no key id, the key does not say which and the build is refused with the paths, never answered with one of them (FDW-8880).
    private IGenericResult<ResolvedReference> ReferencedContainer(
        ContainerAddress owner,
        DataContainerKeyConfiguration keyCfg,
        Dictionary<ContainerAddress, BuiltContainer> built,
        ReferenceIndex references,
        Dictionary<ContainerAddress, IDataContainer> bareNodes)
    {
        var matches = references.Matches(keyCfg);
        if (matches.Count > 1)
        {
            return GenericResult<ResolvedReference>.Failure(DataStoreLoaderLog.BuilderReferencedContainerAmbiguous(
                _logger, keyCfg.Name, owner.Name, keyCfg.ReferencedContainerName ?? string.Empty, string.Join(", ", matches.Select(match => match.Path))));
        }

        if (matches.Count == 1)
            return GenericResult<ResolvedReference>.Success(new ResolvedReference(built[matches[0]], bareNodes[matches[0]]));

        if (!string.IsNullOrEmpty(keyCfg.ReferencedContainerName))
            DataStoreLoaderLog.BuilderReferencedContainerNotFound(_logger, keyCfg.Name, owner.Name, keyCfg.ReferencedContainerName!);

        return GenericResult<ResolvedReference>.Success(ResolvedReference.None);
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
                DataStoreLoaderLog.BuilderKeyFieldNotFound(_logger, KeyFieldReference(kfCfg), keyCfg.Name, owner.Config.Name);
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

    // The key a foreign key references in its referenced container: the one whose id the key states (ReferencedKeyId), else the one of the name it states.
    private static DataContainerKeyConfiguration? ReferencedKey(DataContainerKeyConfiguration keyCfg, DataContainerConfiguration container)
        => keyCfg.ReferencedKeyId is { } referencedKeyId && container.Keys.FirstOrDefault(candidate => candidate.Id == referencedKeyId) is { } byId
            ? byId
            : container.Keys.FirstOrDefault(candidate => !string.IsNullOrEmpty(keyCfg.ReferencedKeyName) && string.Equals(candidate.Name, keyCfg.ReferencedKeyName, StringComparison.Ordinal));

    // The fields of the referenced key, in key order, each resolved to the referenced container's field of that name; a position the
    // referenced container has no field for stays null. Empty when the key references no container, or no key of it can be found.
    private List<IDataField?> ResolveReferencedFields(
        DataContainerKeyConfiguration keyCfg,
        string ownerContainerName,
        BuiltContainer? referencedBuilt)
    {
        if (referencedBuilt is null)
            return []; // none stated, or already logged in ReferencedContainer

        if (keyCfg.ReferencedKeyId is null && string.IsNullOrEmpty(keyCfg.ReferencedKeyName))
            return [];

        var referencedKeyCfg = ReferencedKey(keyCfg, referencedBuilt.Config);

        if (referencedKeyCfg is null)
        {
            DataStoreLoaderLog.BuilderReferencedKeyNotFound(
                _logger, keyCfg.Name, ownerContainerName, keyCfg.ReferencedKeyName ?? string.Empty, referencedBuilt.Config.Name);
            return [];
        }

        var referencedFieldNames = referencedKeyCfg.KeyFields
            .OrderBy(kf => kf.Ordinal)
            .Select(kf => KeyFieldName(kf, referencedBuilt.Config))
            .Where(n => !string.IsNullOrEmpty(n))
            .ToList();

        if (referencedFieldNames.Count == 0)
        {
            DataStoreLoaderLog.BuilderReferencedKeyHasNoField(
                _logger, keyCfg.Name, ownerContainerName, referencedKeyCfg.Name);
            return [];
        }

        var referencedFieldIndex = IndexFields(referencedBuilt.Fields);
        var resolved = new List<IDataField?>(referencedFieldNames.Count);
        foreach (var referencedFieldName in referencedFieldNames)
        {
            if (referencedFieldIndex.TryGetValue(referencedFieldName!, out var field))
            {
                DataStoreLoaderLog.FkReferencedFieldResolved(_logger, keyCfg.Name, ownerContainerName, referencedFieldName!);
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

    // Keyed by the referenced container's path and name: the node a key references is that container's, so its path says which of two same-named containers it is (FDW-8880).
    private static Dictionary<ContainerAddress, IGenericResult<IReadOnlyList<ReferencingKeyBinding>>> BuildReferencingIndex(
        Dictionary<ContainerAddress, BuiltContainer> built,
        Dictionary<ContainerAddress, IDataContainer> bareNodes,
        Dictionary<ContainerAddress, IReadOnlyList<IContainerKey>> keysByContainer)
    {
        var inbound = new Dictionary<ContainerAddress, List<ReferencingKeyBinding>>();
        foreach (var address in built.Keys)
            inbound[address] = [];

        foreach (var (childAddress, keys) in keysByContainer)
        {
            var childNode = bareNodes[childAddress];
            foreach (var key in keys)
            {
                var referenced = key.ReferencedContainer;
                if (referenced is null)
                    continue;

                if (inbound.TryGetValue(new ContainerAddress(referenced.Parent.Name, referenced.Name), out var bindings))
                    bindings.Add(new ReferencingKeyBinding(key, childNode));
            }
        }

        var result = new Dictionary<ContainerAddress, IGenericResult<IReadOnlyList<ReferencingKeyBinding>>>();
        foreach (var (address, bindings) in inbound)
            result[address] = GenericResult<IReadOnlyList<ReferencingKeyBinding>>.Success(bindings);
        return result;
    }

    private static Dictionary<string, IDataField> IndexFields(IReadOnlyList<IDataField> fields)
    {
        var index = new Dictionary<string, IDataField>(fields.Count, StringComparer.Ordinal);
        foreach (var f in fields)
            index[f.Name] = f;
        return index;
    }
}
