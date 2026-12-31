using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Conventions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Data.Abstractions;
using Fdw.Validation.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>
/// Supplies and persists one implementation's own configuration.
/// </summary>
/// <typeparam name="TConfiguration">The implementation this provider reads and writes.</typeparam>
/// <typeparam name="TContract">
/// The domain's implementation contract. A domain registers its implementations by this, so it is
/// what lets one domain hold every provider it has.
/// </typeparam>
/// <remarks>
/// An implementation deals with exactly one kind of configuration; that is what makes it an
/// implementation rather than a domain. Its rows are always reached through the domain that owns
/// them — the caller passes the domain row's durable Id, and the join to the domain's RowId happens
/// inside the query, so no RowId is ever materialised here. There is no case where an
/// implementation has no domain, and so nothing to branch on.
/// <para>
/// A derived provider supplies a name, a data store, a schema and a table, and nothing else.
/// </para>
/// <para>
/// The implementation's children hang from its row. A read loads them, a save re-saves them and a
/// delete retires them, so the provider hands back and takes the whole aggregate.
/// </para>
/// </remarks>
public abstract class ImplementationProviderBase<TConfiguration, TContract>
    : IImplementationConfigurationProvider<TContract>,
      IConfigurationVersionParticipant<TContract>
    where TConfiguration : class, TContract, new()
    where TContract : IImplementationConfiguration
{
    private readonly ILogger<ImplementationProviderBase<TConfiguration, TContract>> _logger;
    private readonly IConfigurationGatewayProvider _gatewayProvider;
    private readonly ImplementationConfigurationCommand<TConfiguration> _commands;
    private readonly ChildSetLoader _children;
    private string? _domainContainer;

    // The place of the rows: stated at construction, or read the first time a row is asked for from a place the store states (FDW-9172). A read that fails is not kept.
    private readonly Func<ConfigurationPlace> _place;
    private ConfigurationPlace? _placed;

    /// <summary>Gets the configuration connection this implementation's rows live on.</summary>
    public string DataStoreName => Place.DataStoreName;

    /// <summary>Gets the schema this implementation's rows live in.</summary>
    public string PathName => Place.PathName;

    private ConfigurationPlace Place => _placed ??= _place();

    /// <inheritdoc/>
    public string ContainerName => _commands.TableName;

    /// <summary>Initializes the provider.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto <paramref name="dataStoreName"/>.</param>
    /// <param name="dataStoreName">The configuration connection the rows live on.</param>
    /// <param name="pathName">The schema the rows live in.</param>
    /// <param name="tableName">The implementation table.</param>
    protected ImplementationProviderBase(
        ILogger<ImplementationProviderBase<TConfiguration, TContract>>? logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string tableName)
        : this(logger, gatewayProvider, () => new ConfigurationPlace(dataStoreName, pathName), tableName)
    {
    }

    /// <summary>Initializes the provider over a place the store states, read the first time a row is asked for (FDW-9172).</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the place's connection.</param>
    /// <param name="place">Reads the place; it throws when the store does not state it, and that is not kept.</param>
    /// <param name="tableName">The implementation table.</param>
    protected ImplementationProviderBase(
        ILogger<ImplementationProviderBase<TConfiguration, TContract>>? logger,
        IConfigurationGatewayProvider gatewayProvider,
        Func<ConfigurationPlace> place,
        string tableName)
    {
        _logger = logger ?? NullLogger<ImplementationProviderBase<TConfiguration, TContract>>.Instance;
        _gatewayProvider = gatewayProvider;
        _place = place;
        _commands = new ImplementationConfigurationCommand<TConfiguration>(
            tableName);
        _children = new ChildSetLoader(_gatewayProvider, () => DataStoreName, _logger.ForOwner<ChildSetLoader>(), LookupContainer, ForeignKeyToOwner, ChildContainer, CascadeOwner);
    }


    /// <inheritdoc cref="IImplementationConfigurationProvider{TContract}.Get(Guid, CancellationToken)"/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<TConfiguration>> Get(Guid domainId, CancellationToken cancellationToken = default)
        => Get(domainId, ConfigurationLevels.WholeAggregate, cancellationToken);

    /// <inheritdoc cref="IImplementationConfigurationProvider{TContract}.Get(Guid, int, CancellationToken)"/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<TConfiguration>> Get(Guid domainId, int levels, CancellationToken cancellationToken = default)
        => ReadCurrent(domainId, levels, null, cancellationToken);

    /// <inheritdoc cref="IImplementationConfigurationProvider{TContract}.Get(Guid, int, ChildNarrowing, CancellationToken)"/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<TConfiguration>> Get(Guid domainId, int levels, ChildNarrowing narrowing, CancellationToken cancellationToken = default)
    {
        return ReadCurrent(domainId, levels, narrowing, cancellationToken);
    }

    // Why the level is checked here (FDW-10483): the log method builds the message it returns at every level, and this one is taken by nobody.
    private void LogComposed(Guid domainId)
    {
        if (_logger.IsEnabled(LogLevel.Trace))
            DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ImplementationComposed(_logger, typeof(TConfiguration).Name, domainId);
    }

    // The current row of one domain member, as the set read of a set of one (FDW-4254), narrowed when asked (FDW-4328).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<TConfiguration>> ReadCurrent(Guid domainId, int levels, ChildNarrowing? narrowing, CancellationToken cancellationToken)
    {
        if (levels < 0)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ReadArgumentOutOfRange(_logger, typeof(TConfiguration).Name, nameof(levels), levels));

        // Why the set read and not Read/Compose (FDW-4254): composing one owner row by row read each child table once per row above it, so a
        // datastore of 500 containers made ~2470 requests (fields, keys and key fields of every container, FDW-4252). The set read is one statement
        // per child table per level whatever the number of rows, and an owner set of one is the same cascade. It reads the current rows, which is
        // what this overload always read; an as-of read and a read inside a unit of work keep Read, which can say which version or which connection.
        // An empty id names no row, as it did on the per-row path: nothing is read and nothing is found.
        if (domainId == Guid.Empty)
        {
            DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ImplementationNotFound(_logger, typeof(TConfiguration).Name, domainId);
            return Result<TConfiguration>.NoValue();
        }

        var set = await ReadSets([domainId], levels, narrowing, oneMember: true, cancellationToken).ConfigureAwait(false);
        if (!set.HasSucceeded(out var setValue)) return set.PassUp<TConfiguration>();

        if (!setValue!.TryGetValue(domainId, out var found))
        {
            DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ImplementationNotFound(_logger, typeof(TConfiguration).Name, domainId);
            return Result<TConfiguration>.NoValue();
        }

        LogComposed(domainId);
        return Result<TConfiguration>.Succeeded(found);
    }

    /// <inheritdoc cref="IImplementationConfigurationProvider{TContract}.Get(Guid, DateTimeOffset, CancellationToken)"/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<TConfiguration>> Get(Guid domainId, DateTimeOffset asOf, CancellationToken cancellationToken = default)
    {
        var rows = await Read(domainId, asOf, ConfigurationLevels.WholeAggregate, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue)) return rows.PassUp<TConfiguration>();

        // Why NoValue: an id with no row as of that time is a read that found nothing (1.x answered a success with null), never a failure (FDW-8212).
        var found = rowsValue?.FirstOrDefault();
        if (found is null)
        {
            DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ImplementationNotFound(_logger, typeof(TConfiguration).Name, domainId);
            return Result<TConfiguration>.NoValue();
        }

        LogComposed(domainId);
        return Result<TConfiguration>.Succeeded(found);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<TChild>>> Get<TOwner, TChild>(
        Guid ownerId, int levels, CancellationToken cancellationToken = default)
    {
        if (levels < 0)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ReadArgumentOutOfRange(_logger, typeof(TChild).Name, nameof(levels), levels));

        // The implementation's own contract names this provider's row; any other owner is a row in
        // its cascade, found by the configuration type its command declares.
        var ownerType = typeof(TOwner).IsAssignableFrom(typeof(TConfiguration)) ? typeof(TConfiguration) : typeof(TOwner);
        var ownerMapper = PocoMapperCollection.ByName(ownerType.Name);
        if (ownerMapper == PocoMapperCollection.NotFound)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.DetachMapperMissing(_logger, ownerType.Name));

        var descriptor = ownerMapper.CascadeChildren.FirstOrDefault(d => !d.IsPropertyCollection && d.ChildType == typeof(TChild));
        if (descriptor is null)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildCollectionNotOnOwner(_logger, ownerType.Name, typeof(TChild).Name));

        var owner = Owner(ownerType, ownerId);
        if (!owner.HasSucceeded(out var ownerValue)) return owner.PassUp<IReadOnlyList<TChild>>();
        var (ownerContainer, filter) = ownerValue;

        var childContainer = ChildContainer(descriptor, ownerType.Name);
        if (!childContainer.HasSucceeded(out var childContainerValue)) return childContainer.PassUp<IReadOnlyList<TChild>>();

        var held = HeldBy(ownerContainer, filter, childContainerValue!);
        if (!held.HasSucceeded(out var heldValue)) return held.PassUp<IReadOnlyList<TChild>>();
        (ownerContainer, filter) = heldValue;

        var join = ForeignKeyToOwner(ownerContainer, childContainerValue!);
        if (!join.HasSucceeded(out var joinValue)) return join.PassUp<IReadOnlyList<TChild>>();

        var items = await ReadChildRows(
            ownerType.Name, descriptor, childContainerValue!, ownerContainer, joinValue.OwnerColumn, filter, joinValue.ChildColumn, null, levels, cancellationToken).ConfigureAwait(false);
        if (!items.HasSucceeded(out var itemsValue)) return items.PassUp<IReadOnlyList<TChild>>();

        DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildReadCompleted(_logger, childContainerValue!, ownerId.ToString(), itemsValue!.Count);
        return Result<IReadOnlyList<TChild>>.Succeeded(itemsValue.Cast<TChild>().ToList());
    }

    // The container a child read joins to and the filter that picks the owner row out of it. This
    // implementation's own row is reached the way Read reaches it: through its Foreign key to the
    // domain row, filtered on the domain's durable Id. A row further down is filtered on the Logical
    // key its own container declares.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<(string Container, OwnerFilter Filter)> Owner(Type ownerType, Guid ownerId)
    {
        if (ownerType == typeof(TConfiguration))
        {
            var join = DomainJoin();
            if (!join.HasSucceeded(out var joinValue)) return join.PassUp<(string, OwnerFilter)>();
            var (foreignKey, domainContainer, joinColumn, keyColumn) = joinValue!;

            if (ownerId == Guid.Empty)
                return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.OwnerLogicalKeyEmpty(
                    _logger, ownerType.Name, domainContainer, keyColumn));

            return Result<(string, OwnerFilter)>.Succeeded((
                _commands.TableName,
                new OwnerFilter(domainContainer, keyColumn, ownerId, new DomainHop(domainContainer, foreignKey, joinColumn))));
        }

        if (ChildCommand(ownerType) is not { } command)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.NoChildCommandForType(_logger, typeof(TConfiguration).Name, ownerType.Name));

        var keys = LookupKeys(command.ContainerName, ownerType.Name);
        if (!keys.HasSucceeded(out var keysValue)) return keys.PassUp<(string, OwnerFilter)>();

        if (ownerId == Guid.Empty)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.OwnerLogicalKeyEmpty(
                _logger, ownerType.Name, command.ContainerName, keysValue.Logical));

        return Result<(string, OwnerFilter)>.Succeeded((
            command.ContainerName,
            new OwnerFilter(command.ContainerName, keysValue.Logical, ownerId)));
    }

    /// <inheritdoc cref="IImplementationConfigurationProvider{TContract}.Get(IEnumerable{Guid}, CancellationToken)"/>
    /// <remarks>
    /// FDW-811 REVERT (2026-09-18): this used to build one batched <c>IRelationshipReadCommand</c>
    /// and hand it to <c>ConnectionBase.ExecuteRelationshipRead</c>'s connection-agnostic default,
    /// on the theory that MsSql/PostgreSql could opt into native batching while every other
    /// connection got the same default fallback "for free". In practice the fallback lived on
    /// <c>ConnectionBase</c> -- the class every connection inherits, including FileSystemConnection,
    /// which has no concept of a SQL-shaped relational batch at all -- and its row materialization
    /// used the non-coercing <c>MapFromDictionary</c> instead of the coercing
    /// <c>RecordDictionaryReader</c>/<c>MapFromReader</c> pair every other FileSystem-backed read
    /// path already used. That silently dropped or mis-typed JSON-sourced Guid/bool columns on every
    /// bulk read with cascade children (confirmed live: reference-api-internal's
    /// AuthenticationService/ResponseBuffering/ForwardedHeaders/AuthChallenge domains all read as
    /// "no row configured" despite the row existing, some via a thrown Guid-cast exception, some via
    /// a swallowed IndexOutOfRangeException that silently returned false/absent instead).
    /// Reverted to a per-id loop through the single-id <see cref="Read"/>/<see cref="Compose"/> path. FDW-4254 replaced that loop (and the
    /// single-id current read, <see cref="Get(Guid, int, CancellationToken)"/>) with <see cref="GetSet"/>: FDW-3906's set read reads through
    /// <see cref="ConfigurationRowReader"/> and the coercing reader, not the ConnectionBase default that FDW-811 broke, and it makes a statement per
    /// table per level instead of one per row. <see cref="Read"/> remains for an as-of read and a read inside a unit of work, which the set read
    /// (current rows, its own connection) does not give.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<TConfiguration>>> Get(
        IEnumerable<Guid> domainIds, CancellationToken cancellationToken = default)
    {
        // FDW-4254: the ids go to the set read in one call (a statement per table per level) and come back in the order asked, those with no
        // row left out, as the per-id loop gave them. The FDW-811 fault above was in a ConnectionBase default; the set read goes through
        // ConfigurationRowReader and the coercing reader, as every other FileSystem-safe read does.
        var asked = domainIds.ToList();
        var set = await GetSet(asked, ConfigurationLevels.WholeAggregate, cancellationToken).ConfigureAwait(false);
        if (!set.HasSucceeded(out var setValue)) return set.PassUp<IReadOnlyList<TConfiguration>>();

        var found = new List<TConfiguration>(setValue!.Count);
        foreach (var domainId in asked)
        {
            if (setValue.TryGetValue(domainId, out var one)) found.Add(one);
        }

        return Result<IReadOnlyList<TConfiguration>>.Succeeded(found);
    }

    /// <inheritdoc cref="IImplementationConfigurationProvider{TContract}.GetSet"/>
    /// <remarks>
    /// The domain rows are read by their durable Ids, then the implementation rows by the physical keys of those domain rows, then each child table
    /// by the physical keys of the rows above it (see <see cref="ChildSetLoader"/>): a statement for each table at each level, a chunk of
    /// <see cref="IConfigurationGatewayProvider.KeyChunkSize"/> keys to a statement. What it reads is what <see cref="Get(Guid, int, CancellationToken)"/> reads for each id
    /// (current, not deleted, the domain row current and not deleted too), and the rows are built the same way.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyDictionary<Guid, TConfiguration>>> GetSet(
        IEnumerable<Guid> domainIds, int levels, CancellationToken cancellationToken = default)
        => ReadSets(domainIds, levels, null, oneMember: false, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyDictionary<Guid, TConfiguration>>> ReadSets(
        IEnumerable<Guid> domainIds, int levels, ChildNarrowing? narrowing, bool oneMember, CancellationToken cancellationToken)
    {
        if (levels < 0)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ReadArgumentOutOfRange(_logger, typeof(TConfiguration).Name, nameof(levels), levels));

        if (_gatewayProvider.KeyChunkSize < 1)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.KeyChunkSizeNotStated(_logger, _commands.TableName, _gatewayProvider.KeyChunkSize));

        var plan = SetPlanFor();
        if (!plan.HasSucceeded(out var planValue)) return plan.PassUp<IReadOnlyDictionary<Guid, TConfiguration>>();

        var wanted = domainIds.Where(id => id != Guid.Empty).Distinct().ToList();
        var found = new Dictionary<Guid, TConfiguration>();
        foreach (var chunk in wanted.Chunk(_gatewayProvider.KeyChunkSize))
        {
            var read = await ReadSet(planValue!, chunk, levels, narrowing, oneMember, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue)) return read.PassUp<IReadOnlyDictionary<Guid, TConfiguration>>();

            foreach (var pair in readValue!)
                found[pair.Key] = pair.Value;
        }

        DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.SetComposed(_logger, typeof(TConfiguration).Name, wanted.Count, found.Count);
        return Result<IReadOnlyDictionary<Guid, TConfiguration>>.Succeeded(found);
    }

    // Everything a set read needs of the store's configuration, resolved once: the domain's container and the field that joins to it, this
    // implementation's container and its physical key, and the mapper that builds its records.
    private sealed record SetPlan(
        IDataContainer Domain, IDataContainer Own, IPocoMapper Mapper, string ForeignKey, string JoinColumn, string KeyColumn, string OwnPhysical);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<SetPlan> SetPlanFor()
    {
        var join = DomainJoin();
        if (!join.HasSucceeded(out var joinValue)) return join.PassUp<SetPlan>();
        var (foreignKey, domainContainer, joinColumn, keyColumn) = joinValue!;

        var domain = LookupContainer(domainContainer);
        if (!domain.HasSucceeded(out var domainValue)) return domain.PassUp<SetPlan>();

        var own = LookupContainer(_commands.TableName);
        if (!own.HasSucceeded(out var ownValue)) return own.PassUp<SetPlan>();

        var physical = ConfigurationKeys.FieldOf(ownValue!.Keys, "Physical");
        if (physical is null)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ContainerKeyNotDeclared(_logger, ownValue.Name, "Physical"));

        var mapper = PocoMapperCollection.ByName(typeof(TConfiguration).Name);
        if (mapper == PocoMapperCollection.NotFound)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.DetachMapperMissing(_logger, typeof(TConfiguration).Name));

        return Result<SetPlan>.Succeeded(new SetPlan(domainValue!, ownValue, mapper, foreignKey, joinColumn, keyColumn, physical));
    }

    private ConfigurationRowReader RowsOf(IDataContainer container)
        => new(_gatewayProvider, DataStoreName, container.Parent.Name, container.Name, _logger.ForOwner<ConfigurationRowReader>());

    private static FilterCondition In(string column, IReadOnlyCollection<object> keys)
        => new() { PropertyName = column, Operator = FilterOperators.ByName("In"), Value = keys.ToList() };

    // One chunk of domain Ids: their domain rows, the implementation rows hanging from those, the children of those rows. Keyed by domain Id.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Dictionary<Guid, TConfiguration>>> ReadSet(
        SetPlan plan, Guid[] domainIds, int levels, ChildNarrowing? narrowing, bool oneMember, CancellationToken ct)
    {
        var domainRows = await RowsOf(plan.Domain).All(In(plan.KeyColumn, [.. domainIds.Cast<object>()]), ct).ConfigureAwait(false);
        if (!domainRows.HasSucceeded(out var domainRowsValue)) return domainRows.PassUp<Dictionary<Guid, TConfiguration>>();

        var domainByKey = DomainsByPhysicalKey(plan, domainRowsValue!);
        if (!domainByKey.HasSucceeded(out var domainByKeyValue)) return domainByKey.PassUp<Dictionary<Guid, TConfiguration>>();
        if (domainByKeyValue!.Count == 0) return Result<Dictionary<Guid, TConfiguration>>.Succeeded([]);

        var ownRows = await RowsOf(plan.Own).All(In(plan.ForeignKey, [.. domainByKeyValue.Values.Select(domain => domain.Key)]), ct).ConfigureAwait(false);
        if (!ownRows.HasSucceeded(out var ownRowsValue)) return ownRows.PassUp<Dictionary<Guid, TConfiguration>>();

        var built = _children.Materialize(plan.Mapper, plan.Own, ownRowsValue!);
        if (!built.HasSucceeded(out var builtValue)) return built.PassUp<Dictionary<Guid, TConfiguration>>();

        var owned = OwnedBy(plan, domainByKeyValue, ownRowsValue!, builtValue!, oneMember);
        if (!owned.HasSucceeded(out var ownedValue)) return owned.PassUp<Dictionary<Guid, TConfiguration>>();

        var children = await _children.Load(ownedValue!.Owners, plan.Mapper, _commands.TableName, levels, narrowing, plan.Domain.Name, ct).ConfigureAwait(false);
        return !children.IsSuccess
            ? children.PassUp<Dictionary<Guid, TConfiguration>>()
            : Result<Dictionary<Guid, TConfiguration>>.Succeeded(ownedValue.ByDomain);
    }

    // The domain rows read, under the text of the physical key an implementation row's Foreign key holds.
    [ReturnsResultCodes(91720)]
    private Result<Dictionary<string, (object Key, Guid Id)>> DomainsByPhysicalKey(SetPlan plan, IReadOnlyList<ConfigurationRow> rows)
    {
        var byKey = new Dictionary<string, (object Key, Guid Id)>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (!row.Columns.TryGetValue(plan.JoinColumn, out var physicalKey) || physicalKey is null)
                return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.SetChildKeyUnreadable(_logger, plan.Domain.Name, plan.JoinColumn));

            if (row.Identifier(plan.KeyColumn) is not { } id)
                return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.SetChildKeyUnreadable(_logger, plan.Domain.Name, plan.KeyColumn));

            byKey[ChildSetLoader.KeyText(physicalKey)] = (physicalKey, id);
        }

        return Result<Dictionary<string, (object Key, Guid Id)>>.Succeeded(byKey);
    }

    private sealed record OwnedRows(List<ConfigurationSetOwner> Owners, Dictionary<Guid, TConfiguration> ByDomain);

    // Each implementation record with the physical key its children hang from and the domain Id that owns it.
    [ReturnsResultCodes(91010, 91067)]
    [ReturnsResultCodeRange(91720, 91721)]
    private Result<OwnedRows> OwnedBy(
        SetPlan plan, Dictionary<string, (object Key, Guid Id)> domains, IReadOnlyList<ConfigurationRow> rows, List<object> built, bool oneMember)
    {
        var owners = new List<ConfigurationSetOwner>(rows.Count);
        var place = new Dictionary<Guid, int>(rows.Count);
        var doubled = new Dictionary<Guid, List<long>>();
        for (var i = 0; i < rows.Count; i++)
        {
            if (!rows[i].Columns.TryGetValue(plan.ForeignKey, out var domainKey) || domainKey is null)
                return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.SetChildKeyUnreadable(_logger, plan.Own.Name, plan.ForeignKey));

            if (!domains.TryGetValue(ChildSetLoader.KeyText(domainKey), out var domain))
                return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.SetChildOrphaned(_logger, plan.Own.Name, ChildSetLoader.KeyText(domainKey)));

            if (rows[i].Number(plan.OwnPhysical) is not { } rowId || built[i] is not TConfiguration record)
                return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.SetChildKeyUnreadable(_logger, plan.Own.Name, plan.OwnPhysical));

            var owner = new ConfigurationSetOwner(record, rowId, domain.Id);
            if (place.TryAdd(domain.Id, owners.Count))
            {
                owners.Add(owner);
                continue;
            }

            var kept = place[domain.Id];
            if (!doubled.TryGetValue(domain.Id, out var rowIds))
                doubled[domain.Id] = rowIds = [owners[kept].RowId];

            rowIds.Add(rowId);
            if (rowId > owners[kept].RowId)
                owners[kept] = owner;
        }

        var single = Doubled(plan, doubled, oneMember);
        if (!single.IsSuccess) return single.PassUp<OwnedRows>();

        return Result<OwnedRows>.Succeeded(new OwnedRows(owners, owners.ToDictionary(row => row.DomainId!.Value, row => (TConfiguration)row.Row)));
    }

    // Two current rows of one member are a corrupted table and not a choice, so a read of the member is refused. A list is not refused as a whole over one member: it takes the
    // member's newest row, because the store answers the rows in any order and the last one read would be chance. Both say it in the log.
    [ReturnsResultCodes(91067)]
    private Result Doubled(SetPlan plan, Dictionary<Guid, List<long>> doubled, bool oneMember)
    {
        foreach (var (domainId, rowIds) in doubled)
        {
            var message = DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ImplementationRowsNotOne(_logger, plan.Own.Name, domainId, string.Join(", ", rowIds.Order()));
            if (oneMember) return Failure.From(message);
        }

        return Result.Succeeded();
    }

    /// <summary>Writes the row and every child that hangs from it into the domain provider's unit of work.</summary>
    /// <remarks>
    /// The row's Foreign key to the domain container is filled from the domain row's key values, through
    /// the key the domain container's configuration lists as referencing this container. The children are
    /// written the same way under the key values this row's write returns.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<ConfigurationWriteResult>> Save(
        TConfiguration record,
        IDataContainer domain,
        IReadOnlyDictionary<string, object?> domainKeyValues,
        ConfigurationWriteScope unit,
        CancellationToken cancellationToken)
    {
        // Why before any row is touched: a configuration its validator refuses (or whose class declares neither a validator nor why it needs none)
        // is refused with nothing written, so there is nothing to roll back (FDW-3541).
        var validated = ConfigurationValidatorRunner.Validate(record, _logger);
        if (!validated.IsSuccess) return validated.PassUp<ConfigurationWriteResult>();

        var own = unit.Container(PathName, _commands.TableName);
        if (!own.HasSucceeded(out var ownValue)) return own.PassUp<ConfigurationWriteResult>();

        var foreignKey = unit.ForeignKeyValues(domain, ownValue!.Name, domainKeyValues);
        if (!foreignKey.HasSucceeded(out var foreignKeyValue)) return foreignKey.PassUp<ConfigurationWriteResult>();

        // A domain row written new in this unit has no rows of this implementation hanging from it, so there is nothing to read or close: the read would
        // only ask for locks on other members' rows after the domain row is held, the order a write of a member must not take (FDW-9458).
        var written = await unit.Write(
            unit.IsNewRow(domainKeyValues)
                ? _commands.Insert(DataStoreName, PathName, record, foreignKeyValue!)
                : _commands.Create(DataStoreName, PathName, record, foreignKeyValue!), Target, cancellationToken).ConfigureAwait(false);
        if (!written.HasSucceeded(out var writtenValue)) return written;
        if (writtenValue?.Written is not { } keys)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.WriteReturnedNoRow(_logger, ownValue.Name));

        DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ImplementationUnderDomain(
            _logger, typeof(TConfiguration).Name, ownValue.Name, "written", domain.Name, writtenValue.Retired.Count);

        // The version this write replaced keeps its children, retired with it: they are current only
        // under the current owner row, and the new version's children are inserted fresh below.
        // A collection the domain row owns (FDW-9499) hangs from the domain's durable Id, so it is kept here and written under the domain row below.
        var domainRow = new DomainRow(domain, domainKeyValues);
        var replaced = await RetireCollections(typeof(TConfiguration), ownValue, writtenValue.Retired, markDeleted: false, domainRow, unit, cancellationToken).ConfigureAwait(false);
        if (!replaced.IsSuccess) return replaced.PassUp<ConfigurationWriteResult>();

        var cascade = await CascadeCollections(record, ownValue, keys, domainRow, unit, cancellationToken).ConfigureAwait(false);
        return cascade.IsSuccess ? written : cascade.PassUp<ConfigurationWriteResult>();
    }

    /// <summary>Retires the row under its domain row and every child under it, marking them deleted, inside the domain provider's unit of work.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal Task<Result> Delete(
        IDataContainer domain,
        IReadOnlyDictionary<string, object?> domainKeyValues,
        ConfigurationWriteScope unit,
        CancellationToken cancellationToken)
        => Retire(domain, domainKeyValues, markDeleted: true, unit, expectedVersion: null, cancellationToken);

    /// <summary>Retires the row under its domain row and every child under it, leaving them in history, inside the domain provider's unit of work.</summary>
    /// <remarks>
    /// For the domain row's new version: the rows that hang from the old version's keys stop being
    /// current, and the row written under the new version's keys replaces them.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal Task<Result> Supersede(
        IDataContainer domain,
        IReadOnlyDictionary<string, object?> domainKeyValues,
        ConfigurationWriteScope unit,
        CancellationToken cancellationToken)
        => Retire(domain, domainKeyValues, markDeleted: false, unit, expectedVersion: null, cancellationToken);

    /// <summary>Retires the row under its domain row only while it is still the expected version (FDW-8366).</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal Task<Result> SupersedeVersion(
        IDataContainer domain,
        IReadOnlyDictionary<string, object?> domainKeyValues,
        IReadOnlyDictionary<string, object?> expectedVersion,
        ConfigurationWriteScope unit,
        CancellationToken cancellationToken)
        => Retire(domain, domainKeyValues, markDeleted: false, unit, expectedVersion, cancellationToken);

    /// <summary>Reads, in the unit, the declared Physical key and its value of the member's current row (FDW-8366).</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<IReadOnlyDictionary<string, object?>?>> ReadVersion(
        Guid domainId, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var own = unit.Container(PathName, _commands.TableName);
        if (!own.HasSucceeded(out var ownValue)) return own.PassUp<IReadOnlyDictionary<string, object?>?>();

        var physical = ConfigurationKeys.FieldOf(ownValue!.Keys, "Physical");
        if (physical is null)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ContainerKeyNotDeclared(_logger, ownValue.Name, "Physical"));

        var join = DomainJoin();
        if (!join.HasSucceeded(out var joinValue)) return join.PassUp<IReadOnlyDictionary<string, object?>?>();
        var (foreignKey, domainContainer, joinColumn, keyColumn) = joinValue!;

        var rows = await unit.Read<IEnumerable<Dictionary<string, object?>>>(
            _commands.GetByParentJoin(DataStoreName, PathName, foreignKey, domainContainer, joinColumn, keyColumn, domainId),
            Target,
            cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue)) return rows.PassUp<IReadOnlyDictionary<string, object?>?>();
        if (rowsValue?.FirstOrDefault() is not { } row)
            return Result<IReadOnlyDictionary<string, object?>?>.NoValue();

        return row.TryGetValue(physical, out var version) && version is not null
            ? Result<IReadOnlyDictionary<string, object?>?>.Succeeded(new Dictionary<string, object?>(StringComparer.Ordinal) { [physical] = version })
            : Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.VersionValueMissing(_logger, ownValue.Name, physical));
    }

    /// <summary>Reads the member's current record in the unit. One that holds child collections is refused (FDW-8366).</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<TConfiguration?>> ReadStored(
        Guid domainId, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var whole = ReadWholeInUnit();
        if (!whole.IsSuccess) return whole.PassUp<TConfiguration?>();

        var rows = await Read(domainId, null, ConfigurationLevels.RecordOnly, cancellationToken, unit).ConfigureAwait(false);
        return !rows.HasSucceeded(out var rowsValue)
            ? rows.PassUp<TConfiguration?>()
            : (rowsValue?.FirstOrDefault()) is { } found ? Result<TConfiguration?>.Succeeded(found) : Result<TConfiguration?>.NoValue();
    }

    /// <summary>Reads the record a member had when it was deleted, in the unit. One that holds child collections is refused (FDW-9987).</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<TConfiguration?>> ReadDeleted(
        Guid domainId, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var whole = ReadWholeInUnit();
        if (!whole.IsSuccess) return whole.PassUp<TConfiguration?>();

        var join = DomainJoin();
        if (!join.HasSucceeded(out var joinValue)) return join.PassUp<TConfiguration?>();
        var (foreignKey, domainContainer, joinColumn, keyColumn) = joinValue;

        var rows = await unit.Read<IEnumerable<TConfiguration>>(
            _commands.GetDeletedByParentJoin(DataStoreName, PathName, foreignKey, domainContainer, joinColumn, keyColumn, domainId),
            Target,
            cancellationToken).ConfigureAwait(false);
        return !rows.HasSucceeded(out var rowsValue)
            ? rows.PassUp<TConfiguration?>()
            : (rowsValue?.FirstOrDefault()) is { } found ? Result<TConfiguration?>.Succeeded(found) : Result<TConfiguration?>.NoValue();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<TContract?>> IConfigurationVersionParticipant<TContract>.ReadWhole(
        Guid domainId, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        // Every row of the record is read on the unit, so none is from a cache.
        var rows = await Read(domainId, null, ConfigurationLevels.WholeAggregate, cancellationToken, unit, childrenInUnit: true).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue))
            return rows.PassUp<TContract?>();

        return rowsValue?.FirstOrDefault() is { } found ? Result<TContract?>.Succeeded(found) : Result<TContract?>.NoValue();
    }

    // Whether a record read in a unit is the whole record: only one that holds no child collections is.
    [ReturnsResultCodes(61013, 61035)]
    private Result ReadWholeInUnit()
    {
        var mapper = PocoMapperCollection.ByName(typeof(TConfiguration).Name);
        if (mapper == PocoMapperCollection.NotFound)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.DetachMapperMissing(_logger, typeof(TConfiguration).Name));

        // Compose reads children through the gateway, so they could be old; a save would write them back over newer ones.
        return mapper.CascadeChildren.Count > 0
            ? Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.StoredReadNeedsNoCollections(_logger, typeof(TConfiguration).Name))
            : Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Retire(
        IDataContainer domain,
        IReadOnlyDictionary<string, object?> domainKeyValues,
        bool markDeleted,
        ConfigurationWriteScope unit,
        IReadOnlyDictionary<string, object?>? expectedVersion,
        CancellationToken cancellationToken)
    {
        var own = unit.Container(PathName, _commands.TableName);
        if (!own.HasSucceeded(out var ownValue)) return own.PassUp();

        var foreignKey = unit.ForeignKeyValues(domain, ownValue!.Name, domainKeyValues);
        if (!foreignKey.HasSucceeded(out var foreignKeyValue)) return foreignKey.PassUp();

        var retired = await unit.Write(
            expectedVersion is null
                ? _commands.Retire(DataStoreName, PathName, foreignKeyValue!, markDeleted)
                : _commands.RetireVersion(DataStoreName, PathName, foreignKeyValue!, expectedVersion),
            Target,
            cancellationToken).ConfigureAwait(false);
        if (!retired.HasSucceeded(out var retiredValue)) return retired.PassUp();

        DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ImplementationUnderDomain(
            _logger, typeof(TConfiguration).Name, ownValue.Name, markDeleted ? "deleted" : "superseded", domain.Name, retiredValue!.Retired.Count);

        return await RetireCollections(typeof(TConfiguration), ownValue, retiredValue.Retired, markDeleted, new DomainRow(domain, domainKeyValues), unit, cancellationToken).ConfigureAwait(false);
    }

    // An implementation row is always reached through its domain: the id is the DOMAIN row's, and
    // the join resolves it to this row on the domain's RowId. There is no implementation without a
    // domain, so there is no other way in and nothing to decide.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IEnumerable<TConfiguration>>> Read(
        Guid domainId, DateTimeOffset? asOf, int levels, CancellationToken ct, ConfigurationWriteScope? unit = null, bool childrenInUnit = false)
    {
        if (domainId == Guid.Empty)
            return Result<IEnumerable<TConfiguration>>.Succeeded([]);

        var gateway = _gatewayProvider.Get(DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue)) return gateway.PassUp<IEnumerable<TConfiguration>>();

        var join = DomainJoin();
        if (!join.HasSucceeded(out var joinValue)) return join.PassUp<IEnumerable<TConfiguration>>();
        var (foreignKey, domainContainer, joinColumn, keyColumn) = joinValue!;

        // Inside a unit, on the unit: a delete that is one of several reads rows the unit has
        // already locked, and a second connection would wait on them until the command times out.
        var command = _commands.GetByParentJoin(
            DataStoreName, PathName, foreignKey, domainContainer, joinColumn, keyColumn, domainId, asOf);
        var rows = unit is null
            ? await gatewayValue!.Execute<IEnumerable<TConfiguration>>(command, Target, ct).ConfigureAwait(false)
            : await unit.Read<IEnumerable<TConfiguration>>(command, Target, ct).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue)) return rows;

        // The implementation row's children hang from its RowId. It is reached the way this read reached
        // the row: through its Foreign key to the domain row, whose durable Id is the one asked for.
        var owner = new OwnerFilter(domainContainer, keyColumn, domainId, new DomainHop(domainContainer, foreignKey, joinColumn));
        var composed = await Compose(rowsValue, asOf, levels, ct, owner, childrenInUnit ? unit : null).ConfigureAwait(false);
        // Why the null check (FDW-8212): a None of a type that can hold null answers HasSucceeded with null, and PassUp keeps it a None.
        return composed.HasSucceeded(out var composedValue) && composedValue is not null
            ? Result<IEnumerable<TConfiguration>>.Succeeded(composedValue)
            : composed.PassUp<IEnumerable<TConfiguration>>();
    }



    // The join from this implementation's rows to their domain rows: this container's owner key to the
    // domain provider's container (named when the domain provider registered this provider), the domain
    // field it references, and the domain's durable-Id field that reads filter on.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<(string ForeignKey, string DomainContainer, string JoinColumn, string KeyColumn)> DomainJoin()
    {
        var gateway = _gatewayProvider.Get(DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue)) return gateway.PassUp<(string, string, string, string)>();

        if (gatewayValue!.DataStores.FirstOrDefault(s => string.Equals(s.Name, DataStoreName, StringComparison.Ordinal)) is not { } heldStore)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ContainerNotFoundInStore(_logger, typeof(TConfiguration).Name, _commands.TableName, DataStoreName));

        var container = heldStore.Path(PathName);
        if (container.IsCancelled) return container.PassUp<(string, string, string, string)>();

        if (!container.HasSucceeded(out var pathValue) || pathValue is null)
            return container.Caused(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ContainerNotFoundInStore(_logger, typeof(TConfiguration).Name, _commands.TableName, DataStoreName)).PassUp<(string ForeignKey, string DomainContainer, string JoinColumn, string KeyColumn)>();

        var own = pathValue.Container(_commands.TableName);
        if (own.IsCancelled) return own.PassUp<(string, string, string, string)>();

        if (!own.HasSucceeded(out var ownValue) || ownValue is null)
            return own.Caused(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ContainerNotFoundInStore(_logger, typeof(TConfiguration).Name, _commands.TableName, DataStoreName)).PassUp<(string ForeignKey, string DomainContainer, string JoinColumn, string KeyColumn)>();

        return JoinToDomain(pathValue, ownValue);
    }

    // DomainJoin's second half, from the path and this provider's own container: the domain container and the join to it. Apart from
    // DomainJoin so its cancel guards keep it under FDW007's limit.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<(string ForeignKey, string DomainContainer, string JoinColumn, string KeyColumn)> JoinToDomain(IDataNodePath path, IDataContainer own)
    {
        // The key to the domain is this container's owner key to the domain provider's container,
        // which the domain provider named when it registered this provider.
        if (_domainContainer is null)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.DomainNotAttached(_logger, typeof(TConfiguration).Name, _commands.TableName));

        var domain = path.Container(_domainContainer);
        if (domain.IsCancelled) return domain.PassUp<(string, string, string, string)>();

        if (!domain.HasSucceeded(out var domainValue) || domainValue is null)
            return domain.Caused(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ContainerNotFoundInStore(_logger, typeof(TConfiguration).Name, _domainContainer, DataStoreName)).PassUp<(string ForeignKey, string DomainContainer, string JoinColumn, string KeyColumn)>();

        var binding = ConfigurationWriteScope.OwnerBinding(_logger, domainValue, own.Name);
        if (!binding.HasSucceeded(out var bindingValue)) return binding.PassUp<(string, string, string, string)>();
        var fk = bindingValue!.Key;

        var joinColumn = fk.KeyFields[0].ReferencedField!.Name;              // the domain's Physical key field the FK holds
        var keyColumn = ConfigurationKeys.FieldOf(domainValue.Keys, "Logical");         // the domain's durable Id — what filters
        if (keyColumn is null)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.NoSuitableKeyForContainer(_logger, typeof(TConfiguration).Name, domainValue.Name));

        return Result<(string ForeignKey, string DomainContainer, string JoinColumn, string KeyColumn)>.Succeeded((fk.KeyFields[0].LocalField.Name, domainValue.Name, joinColumn, keyColumn));
    }

    // ── the domain's contract ───────────────────────────────────────────────
    // What a domain registers this under. Explicit where the contract shares a signature with the
    // typed surface but not its return type; the reads hand back the same instance, and the one write
    // narrows the contract to the configuration this provider writes, or says why it cannot.

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<TContract>> IImplementationConfigurationProvider<TContract>.Get(
        Guid domainId, CancellationToken cancellationToken)
    {
        var found = await Get(domainId, cancellationToken).ConfigureAwait(false);
        // Why the null check (FDW-8212): a None of a type that can hold null answers HasSucceeded with null, and PassUp keeps it a None.
        return found.HasSucceeded(out var foundValue) && foundValue is not null
            ? Result<TContract>.Succeeded(foundValue)
            : found.PassUp<TContract>();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<TContract>> IImplementationConfigurationProvider<TContract>.Get(
        Guid domainId, int levels, CancellationToken cancellationToken)
    {
        var found = await Get(domainId, levels, cancellationToken).ConfigureAwait(false);
        // Why the null check (FDW-8212): a None of a type that can hold null answers HasSucceeded with null, and PassUp keeps it a None.
        return found.HasSucceeded(out var foundValue) && foundValue is not null
            ? Result<TContract>.Succeeded(foundValue)
            : found.PassUp<TContract>();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<TContract>> IImplementationConfigurationProvider<TContract>.Get(
        Guid domainId, int levels, ChildNarrowing narrowing, CancellationToken cancellationToken)
    {
        var found = await Get(domainId, levels, narrowing, cancellationToken).ConfigureAwait(false);
        // Why the null check (FDW-8212): a None of a type that can hold null answers HasSucceeded with null, and PassUp keeps it a None.
        return found.HasSucceeded(out var foundValue) && foundValue is not null
            ? Result<TContract>.Succeeded(foundValue)
            : found.PassUp<TContract>();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<TContract>> IImplementationConfigurationProvider<TContract>.Get(
        Guid domainId, DateTimeOffset asOf, CancellationToken cancellationToken)
    {
        var found = await Get(domainId, asOf, cancellationToken).ConfigureAwait(false);
        // Why the null check (FDW-8212): a None of a type that can hold null answers HasSucceeded with null, and PassUp keeps it a None.
        return found.HasSucceeded(out var foundValue) && foundValue is not null
            ? Result<TContract>.Succeeded(foundValue)
            : found.PassUp<TContract>();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IReadOnlyList<TContract>>> IImplementationConfigurationProvider<TContract>.Get(
        IEnumerable<Guid> domainIds, CancellationToken cancellationToken)
    {
        var found = await Get(domainIds, cancellationToken).ConfigureAwait(false);
        // Why the null check (FDW-8212): a None of a type that can hold null answers HasSucceeded with null, and PassUp keeps it a None.
        return found.HasSucceeded(out var foundValue) && foundValue is not null
            ? Result<IReadOnlyList<TContract>>.Succeeded(foundValue)
            : found.PassUp<IReadOnlyList<TContract>>();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IReadOnlyDictionary<Guid, TContract>>> IImplementationConfigurationProvider<TContract>.GetSet(
        IEnumerable<Guid> domainIds, int levels, CancellationToken cancellationToken)
    {
        var found = await GetSet(domainIds, levels, cancellationToken).ConfigureAwait(false);
        return found.HasSucceeded(out var foundValue)
            ? Result<IReadOnlyDictionary<Guid, TContract>>.Succeeded(foundValue!.ToDictionary(pair => pair.Key, pair => (TContract)pair.Value))
            : found.PassUp<IReadOnlyDictionary<Guid, TContract>>();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<ConfigurationWriteResult>> IConfigurationWriteParticipant<TContract>.Save(
        TContract record,
        IDataContainer domain,
        IReadOnlyDictionary<string, object?> domainKeyValues,
        ConfigurationWriteScope unit,
        CancellationToken cancellationToken)
        => record is TConfiguration typed
            ? await Save(typed, domain, domainKeyValues, unit, cancellationToken).ConfigureAwait(false)
            : Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.UntypedSaveTypeMismatch(
                    _logger, typeof(TConfiguration).Name, record?.GetType().Name ?? LogPlaceholders.Null));

    Type IConfigurationWriteParticipant<TContract>.ConfigurationType => typeof(TConfiguration);

    void IConfigurationWriteParticipant<TContract>.AttachDomain(string domainContainerName)
    {
        _domainContainer = domainContainerName;
        DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.DomainAttached(_logger, typeof(TConfiguration).Name, _commands.TableName, domainContainerName);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> IConfigurationWriteParticipant<TContract>.Delete(
        IDataContainer domain,
        IReadOnlyDictionary<string, object?> domainKeyValues,
        ConfigurationWriteScope unit,
        CancellationToken cancellationToken) =>
        Delete(domain, domainKeyValues, unit, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> IConfigurationSupersedeParticipant<TContract>.Supersede(
        IDataContainer domain,
        IReadOnlyDictionary<string, object?> domainKeyValues,
        ConfigurationWriteScope unit,
        CancellationToken cancellationToken) =>
        Supersede(domain, domainKeyValues, unit, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IReadOnlyDictionary<string, object?>?>> IConfigurationVersionParticipant<TContract>.ReadVersion(
        Guid domainId, ConfigurationWriteScope unit, CancellationToken cancellationToken) =>
        ReadVersion(domainId, unit, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<TContract?>> IConfigurationVersionParticipant<TContract>.ReadStored(
        Guid domainId, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var found = await ReadStored(domainId, unit, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<TContract?>();

        return foundValue is null ? Result<TContract?>.NoValue() : Result<TContract?>.Succeeded(foundValue);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<TContract?>> IConfigurationVersionParticipant<TContract>.ReadDeleted(
        Guid domainId, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        var found = await ReadDeleted(domainId, unit, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue)) return found.PassUp<TContract?>();

        return foundValue is null ? Result<TContract?>.NoValue() : Result<TContract?>.Succeeded(foundValue);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> IConfigurationVersionParticipant<TContract>.SupersedeVersion(
        IDataContainer domain,
        IReadOnlyDictionary<string, object?> domainKeyValues,
        IReadOnlyDictionary<string, object?> expectedVersion,
        ConfigurationWriteScope unit,
        CancellationToken cancellationToken) =>
        SupersedeVersion(domain, domainKeyValues, expectedVersion, unit, cancellationToken);

    // ── the child cascade ───────────────────────────────────────────────────
    // An implementation's children hang from its row. The generated mapper lists each child collection;
    // its table is the one its element type's command declares (a name/value collection's, the one its
    // [ConfigurationChildTable] declares), and the column holding the owner is the Foreign key that table
    // declares to the owner's container, read from the DataStore configuration. A read joins on that key
    // and recurses; a write fills it from the key values the owner's write returns.

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<TConfiguration>>> Compose(
        IEnumerable<TConfiguration>? rows, DateTimeOffset? asOf, int levels, CancellationToken ct, OwnerFilter? owner = null, ConfigurationWriteScope? unit = null)
    {
        var composed = new List<TConfiguration>();
        if (rows is null)
            return Result<IReadOnlyList<TConfiguration>>.Succeeded(composed);

        var mapper = PocoMapperCollection.ByName(typeof(TConfiguration).Name);
        foreach (var row in rows)
        {
            if (mapper == PocoMapperCollection.NotFound)
                return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.DetachMapperMissing(_logger, typeof(TConfiguration).Name));

            // The gateway owns its cached rows. Domain composition replaces Id with the domain Id;
            // doing that on the cached implementation makes later child joins use the wrong owner Id.
            // The copy is built by the mapper and not by SetValue, which cannot set an init-only property: it would lose those values, and a
            // change that saves the record it read (ChangeStored) would write the loss back (FDW-8366).
            var copy = mapper.MapFromDictionary(
                mapper.MapToParameters(row).ToDictionary(parameter => parameter.Key, parameter => parameter.Value, StringComparer.Ordinal), _logger);
            if (!copy.HasSucceeded(out var copyValue)) return copy.PassUp<IReadOnlyList<TConfiguration>>();
            if (copyValue is not TConfiguration detached)
                return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.SetRowNotBuilt(_logger, _commands.TableName));

            var children = await LoadChildrenInto(detached, mapper, _commands.TableName, asOf, levels, ct, owner, unit).ConfigureAwait(false);
            // The children's own result passes up: a cancel stays cancelled (FDW-6830), and a failure keeps its number and can still be retried (FDW-10131).
            if (!children.IsSuccess)
            {
                if (children.IsFailure) DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.AggregateChildrenUnloaded(_logger, typeof(TConfiguration).Name, children.CurrentMessage);
                return children.PassUp<IReadOnlyList<TConfiguration>>();
            }

            composed.Add(detached);
        }

        return Result<IReadOnlyList<TConfiguration>>.Succeeded(composed);
    }

    // Which owner row a child query is filtered to. An implementation row is reached through its Foreign
    // key to the domain row, filtered on the domain's durable Id (Hop set). A child row that owns rows of
    // its own is filtered on the key its container declares.
    private sealed record DomainHop(string DomainContainer, string OwnerForeignKey, string DomainJoinColumn);

    private sealed record OwnerFilter(string Container, string Column, Guid Id, DomainHop? Hop = null);

    // Why a result: a record whose children could not be loaded used to load as a success without
    // them, and looked complete to every caller. Every failure below now reaches Compose, which
    // refuses the record instead.
    // A level is one hop down the cascade, name/value collections included: each is a query per owner
    // row. At zero the row is composed without its collections, which stay empty -- not read, not none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> LoadChildrenInto(object ownerRow, IPocoMapper ownerMapper, string ownerContainerName, DateTimeOffset? asOf, int levels, CancellationToken ct, OwnerFilter? owner = null, ConfigurationWriteScope? unit = null)
    {
        // A list of the owner's own type is a tree, attached by the domain provider (see ConfigurationTrees); it is not a child table.
        var descriptors = ownerMapper.CascadeChildren.Where(d => !ConfigurationTrees.IsTree(d, ownerRow.GetType())).ToList();
        if (descriptors.Count == 0 || levels <= 0)
            return Result.Succeeded();

        if (owner is not null)
        {
            for (var i = 0; i < descriptors.Count; i++)
            {
                var loaded = await LoadChild(ownerRow, ownerContainerName, owner, descriptors[i], asOf, levels, ct, unit).ConfigureAwait(false);
                if (!loaded.IsSuccess)
                    return loaded;
            }

            return Result.Succeeded();
        }

        var keys = LookupKeys(ownerContainerName, ownerRow.GetType().Name);
        if (!keys.HasSucceeded(out var keysValue))
            return keys.PassUp();

        // The owner's identity is whatever its container declares as the Logical key, read by that
        // name. It used to be read from a property hardcoded to "Id", which stopped resolving when
        // an implementation record became identified by its domain ({Domain}Id) instead of carrying
        // an Id of its own: the lookup returned Guid.Empty and this method returned early, so the
        // aggregate loaded with NO children and said nothing. AuthDb came back with zero paths and
        // every token check failed on a path that was present in the database the whole time.
        var parameters = ownerMapper.MapToParameters(ownerRow);
        if (!parameters.TryGetValue(keysValue.Logical, out var idObj) || idObj is not Guid ownerId)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.OwnerLogicalKeyMissing(
                _logger, ownerRow.GetType().Name, ownerContainerName, keysValue.Logical));

        if (ownerId == Guid.Empty)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.OwnerLogicalKeyEmpty(
                _logger, ownerRow.GetType().Name, ownerContainerName, keysValue.Logical));

        var byOwnKey = new OwnerFilter(ownerContainerName, keysValue.Logical, ownerId);
        for (var i = 0; i < descriptors.Count; i++)
        {
            var loaded = await LoadChild(ownerRow, ownerContainerName, byOwnKey, descriptors[i], asOf, levels, ct, unit).ConfigureAwait(false);
            if (!loaded.IsSuccess)
                return loaded;
        }

        return Result.Succeeded();
    }

    // Why the lookups' own messages: each has already logged its cause; this carries it up unchanged.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> LoadChild(object ownerRow, string ownerContainer, OwnerFilter owner, IChildCascadeDescriptor descriptor, DateTimeOffset? asOf, int levels, CancellationToken ct, ConfigurationWriteScope? unit = null)
    {
        var childContainer = ChildContainer(descriptor, ownerRow.GetType().Name);
        if (!childContainer.HasSucceeded(out var childContainerValue))
            return childContainer.PassUp();

        var held = HeldBy(ownerContainer, owner, childContainerValue!);
        if (!held.HasSucceeded(out var heldValue))
            return held.PassUp();

        (ownerContainer, owner) = heldValue;
        var join = ForeignKeyToOwner(ownerContainer, childContainerValue!);
        if (!join.HasSucceeded(out var joinValue))
            return join.PassUp();

        return descriptor.IsPropertyCollection
            ? await LoadKvpChild(ownerRow, descriptor, childContainerValue!, ownerContainer, joinValue.OwnerColumn, owner, joinValue.ChildColumn, asOf, ct, unit).ConfigureAwait(false)
            : await LoadTypedListChild(ownerRow, descriptor, childContainerValue!, ownerContainer, joinValue.OwnerColumn, owner, joinValue.ChildColumn, asOf, levels, ct, unit).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> LoadKvpChild(
        object ownerRow,
        IChildCascadeDescriptor descriptor,
        string childContainerName,
        string ownerContainer,
        string ownerJoinColumn,
        OwnerFilter owner,
        string fkColumn,
        DateTimeOffset? asOf,
        CancellationToken ct,
        ConfigurationWriteScope? unit = null)
    {
        var container = LookupContainer(childContainerName);
        if (!container.HasSucceeded(out var containerValue))
            return container.PassUp();

        var target = ContainerTarget(containerValue!);
        var cmd = BuildChildJoinQuery(DataStoreName, containerValue!, fkColumn, ownerContainer, ownerJoinColumn, owner, asOf);
        var gateway = Gateway();
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp();

        var kvpResult = unit is null
            ? await gatewayValue!.Execute<IEnumerable<KeyValueRow>>(cmd, target, ct).ConfigureAwait(false)
            : await unit.Read<IEnumerable<KeyValueRow>>(cmd, target, ct).ConfigureAwait(false);
        if (!kvpResult.HasSucceeded(out var kvpResultValue))
            return kvpResult.PassUp();

        if (kvpResultValue is null)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildQueryReturnedNoResult(
                _logger, childContainerName, owner.Id.ToString()));

        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var kvp in kvpResultValue)
        {
            if (!string.IsNullOrEmpty(kvp.Name))
                values[kvp.Name] = kvp.Value;
        }

        descriptor.FillDictionary(ownerRow, values);
        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> LoadTypedListChild(
        object ownerRow,
        IChildCascadeDescriptor descriptor,
        string childContainerName,
        string ownerContainer,
        string ownerJoinColumn,
        OwnerFilter owner,
        string fkColumn,
        DateTimeOffset? asOf,
        int levels,
        CancellationToken ct,
        ConfigurationWriteScope? unit = null)
    {
        var items = await ReadChildRows(
            ownerRow.GetType().Name, descriptor, childContainerName, ownerContainer, ownerJoinColumn, owner, fkColumn, asOf, levels - 1, ct, unit).ConfigureAwait(false);
        if (!items.HasSucceeded(out var itemsValue))
            return items.PassUp();

        descriptor.SetCollection(ownerRow, itemsValue!);
        DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildReadCompleted(_logger, childContainerName, owner.Id.ToString(), itemsValue!.Count);
        return Result.Succeeded();
    }

    // One owner's rows of one typed-list collection, each composed to childLevels. The owner row is
    // never touched here, so the same read serves a whole-aggregate compose and a single-collection
    // read that has no owner row at all.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IList>> ReadChildRows(
        string ownerTypeName,
        IChildCascadeDescriptor descriptor,
        string childContainerName,
        string ownerContainer,
        string ownerJoinColumn,
        OwnerFilter owner,
        string fkColumn,
        DateTimeOffset? asOf,
        int childLevels,
        CancellationToken ct,
        ConfigurationWriteScope? unit = null)
    {
        var childMapper = PocoMapperCollection.ByName(descriptor.ChildTypeName);
        if (childMapper == PocoMapperCollection.NotFound)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildMapperMissing(
                _logger, descriptor.ChildTypeName, ownerTypeName));

        var container = LookupContainer(childContainerName);
        if (!container.HasSucceeded(out var containerValue))
            return container.PassUp<IList>();

        var target = ContainerTarget(containerValue!);
        DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildReadStarting(_logger, DataStoreName, containerValue!.Parent.Name, childContainerName, ownerContainer, owner.Id.ToString(), fkColumn);
        var cmd = BuildChildJoinQuery(DataStoreName, containerValue!, fkColumn, ownerContainer, ownerJoinColumn, owner, asOf);
        var items = await ChildItems(cmd, target, containerValue!, descriptor, childMapper, owner.Id, unit, ct).ConfigureAwait(false);
        if (!items.HasSucceeded(out var typedList) || typedList is null)
            return items.PassUp<IList>();

        // Compose the grandchildren BEFORE handing the list to the owner. The owner row is very
        // often a shared instance -- the gateway caches query results in an IMemoryCache, which
        // returns the same object to every caller -- so anything reachable from it is reachable
        // by another request mid-composition. Publishing first and filling after made a freshly
        // read row visible in its empty state: for the AuthDb store that meant a path with no
        // containers, so the RevokedAccessToken lookup failed, the revocation check failed, and
        // LocalKeyAuthenticationHandler refused a valid token. Five concurrent authenticated
        // requests reliably lost four of them (API-164); serial ones always passed, because
        // nobody else was looking during the window.
        //
        // Depth-first then one assignment closes it: the collection goes from complete to
        // complete, never through empty. It does not make the cached aggregate safe to MUTATE
        // concurrently -- two composers still race to assign -- but both now assign a whole
        // answer, and either is correct.
        foreach (var item in typedList)
        {
            if (item is null)
                continue;

            var grandchildren = await LoadChildrenInto(item, childMapper, childContainerName, asOf, childLevels, ct, unit: unit).ConfigureAwait(false);
            if (!grandchildren.IsSuccess)
                return grandchildren.PassUp<IList>();
        }

        return Result<IList>.Succeeded(typedList);
    }

        // The rows of one child query, each as a record of its own. On a unit the store's rows are built through the mapper's reader, as a set load builds them.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IList>> ChildItems(
        IDataCommand cmd, DataStoreTarget target, IDataContainer container, IChildCascadeDescriptor descriptor, IPocoMapper childMapper, Guid ownerId,
        ConfigurationWriteScope? unit, CancellationToken ct)
    {
        var typedList = childMapper.CreateList();
        if (unit is not null)
        {
            var read = await unit.Read<IEnumerable<Dictionary<string, object?>>>(cmd, target, ct).ConfigureAwait(false);
            if (!read.HasSucceeded(out var stored))
                return read.PassUp<IList>();

            if (stored is null)
                return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildQueryReturnedNoResult(
                    _logger, container.Name, ownerId.ToString()));

            await using var reader = new RecordDictionaryReader(stored.ToList<IReadOnlyDictionary<string, object?>>());
            while (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                var built = childMapper.MapFromReader(reader, container, _logger);
                if (!built.HasSucceeded(out var builtValue))
                    return built.PassUp<IList>();

                if (builtValue is null)
                    return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.SetRowNotBuilt(_logger, container.Name));

                typedList.Add(builtValue);
            }

            return Result<IList>.Succeeded(typedList);
        }

        var gateway = Gateway();
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp<IList>();

        var rowsResult = await gatewayValue!.Execute(cmd, target, descriptor.ChildType, ct).ConfigureAwait(false);
        if (!rowsResult.HasSucceeded(out var rows))
            return rowsResult.PassUp<IList>();

        if (rows is null)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildQueryReturnedNoResult(
                _logger, container.Name, ownerId.ToString()));

        // A copy of each row, never the row itself. The gateway caches this read and hands the same row objects
        // to every reader, and the grandchildren below are set ON these items: composing onto a shared row is
        // how one request saw another's half-built aggregate (API-164, FDW-742). The copy is made from the
        // row's own typed values, so it is the same record with empty collections to fill.
        foreach (var item in rows)
        {
            var copy = childMapper.MapFromDictionary(childMapper.MapToParameters(item).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal), _logger);
            if (!copy.HasSucceeded(out var copyValue) || copyValue is not { } detached)
                return copy.PassUp<IList>();

            typedList.Add(detached);
        }

        return Result<IList>.Succeeded(typedList);
    }

/// <summary>Builds the query that loads one child collection of an implementation row.</summary>
    /// <remarks>
    /// Filters the child's own IsCurrent and IsDeleted as well as the owner's. Filtering only the
    /// owner composed every retired version and every deleted row of the child into the collection:
    /// a detached workspace resource stayed on the map, and readiness kept counting it (FDW-795).
    /// </remarks>
    private static IDataCommand BuildChildJoinQuery(
        string dataStoreName,
        IDataContainer child,
        string fkColumn,
        string ownerContainer,
        string ownerJoinColumn,
        OwnerFilter owner,
        DateTimeOffset? asOf)
    {
        var builder = new QueryCommandBuilder<object>(dataStoreName, child.Parent.Name, child.Name)
            .Join(ownerContainer, fkColumn, ownerJoinColumn);

        // An implementation owner: on from its row to the domain row, through its Foreign key to it.
        if (owner.Hop is { } hop)
            builder = builder
                .JoinFrom(ownerContainer, hop.DomainContainer, hop.OwnerForeignKey, hop.DomainJoinColumn)
                .Where(string.Concat(hop.DomainContainer, ".IsCurrent"), true)
                .Where(string.Concat(hop.DomainContainer, ".IsDeleted"), false);

        builder = asOf is null
            ? builder.Where(string.Concat(ownerContainer, ".IsCurrent"), true)
            : builder
                .Where(string.Concat(ownerContainer, ".EffectiveStart"), FilterOperators.ByName("LessThanOrEqual"), asOf.Value)
                .BeginOrGroup()
                    .Where(string.Concat(ownerContainer, ".EffectiveEnd"), FilterOperators.ByName("GreaterThan"), asOf.Value)
                    .Where(string.Concat(ownerContainer, ".EffectiveEnd"), FilterOperators.ByName("IsNull"), null)
                .EndGroup();

        // The child is versioned exactly as its owner is: only its current row is part of the
        // composed collection, and a deleted child is not part of it at any time.
        if (asOf is null)
            builder = builder.Where("IsCurrent", true);

        return builder
            .Where("IsDeleted", false)
            .Where(string.Concat(ownerContainer, ".IsDeleted"), false)
            .Where(string.Concat(owner.Container, ".", owner.Column), owner.Id)
            .Build().Command;
    }


    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<(string Physical, string Logical)> LookupKeys(string containerName, string rowTypeName)
    {
        var containerResult = LookupContainer(containerName);
        if (!containerResult.HasSucceeded(out var container))
            return containerResult.PassUp<(string Physical, string Logical)>();

        var physical = ConfigurationKeys.FieldOf(container!.Keys, "Physical");
        if (physical is null)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ContainerKeyNotDeclared(_logger, containerName, "Physical"));

        var logical = ConfigurationKeys.FieldOf(container.Keys, "Logical");
        if (logical is null)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ContainerKeyNotDeclared(_logger, containerName, "Logical"));

        return Result<(string Physical, string Logical)>.Succeeded((physical, logical));
    }

    // The table a child collection's rows live in: a typed-list child's is the one its element type's
    // ConfigurationCommands TypeOption declares; a name/value child's is the one its
    // [ConfigurationChildTable] declares. Neither is derived from a name.
    [ReturnsResultCodes(61001, 61021)]
    private Result<string> ChildContainer(IChildCascadeDescriptor descriptor, string ownerTypeName)
    {
        if (descriptor.IsPropertyCollection)
            return string.IsNullOrEmpty(descriptor.ChildContainerName)
                ? Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildTableNotDeclared(_logger, ownerTypeName, descriptor.BoundPropertyName))
                : Result<string>.Succeeded(descriptor.ChildContainerName);

        return ChildCommand(descriptor.ChildType) is { } command
            ? Result<string>.Succeeded(command.ContainerName)
            : Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.NoChildCommandForType(_logger, ownerTypeName, descriptor.ChildTypeName));
    }

    private static IConfigurationCommands? ChildCommand(Type childType)
        => ConfigurationChildCommands.For(childType);

    // The Foreign key the child's container declares to the owner's container, from the owner's configured
    // ReferencingKeys: its column on the child, and the owner field it references.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<(string ChildColumn, string OwnerColumn)> ForeignKeyToOwner(string ownerContainerName, string childContainerName)
    {
        var owner = LookupContainer(ownerContainerName);
        if (!owner.HasSucceeded(out var ownerValue)) return owner.PassUp<(string, string)>();

        var binding = ConfigurationWriteScope.OwnerBinding(_logger, ownerValue!, childContainerName);
        if (!binding.HasSucceeded(out var bindingValue)) return binding.PassUp<(string, string)>();

        var key = bindingValue!.Key;
        if (key.KeyFields.Count != 1)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.CompositeForeignKeyToParent(_logger, key.KeyName, childContainerName, ownerContainerName, key.KeyFields.Count));
        if (key.KeyFields[0].ReferencedField is not { } referenced)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ReferencedValueMissing(_logger, key.KeyName, childContainerName, ownerContainerName, "(unresolved)"));

        DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ForeignKeyFilled(
            _logger, key.KeyName, childContainerName, ownerContainerName, $"{key.KeyFields[0].LocalField.Name}={referenced.Name}");
        return Result<(string, string)>.Succeeded((key.KeyFields[0].LocalField.Name, referenced.Name));
    }

    // The domain row above this implementation's row, as a write reached it: its container and the key values of its current version.
    private sealed record DomainRow(IDataContainer Container, IReadOnlyDictionary<string, object?> KeyValues);

    // Which container a child collection of this implementation's row hangs from (FDW-9499): its own, or the domain container above it when the
    // child declares its owner key to the domain row and no key to the implementation's. A collection every implementation of a domain shares (an
    // evaluation's rules) is written under the domain row, so a new implementation never edits its table. Which one is configuration, never a guess:
    // a child with keys to both is refused, and one the domain row owns must reference the domain's durable Id, so it outlives the domain's versions.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<string> CascadeOwner(string ownContainer, string domainContainer, string childContainer)
    {
        var domain = LookupContainer(domainContainer);
        if (!domain.HasSucceeded(out var domainValue)) return domain.PassUp<string>();

        var byDomain = DeclaresKeyTo(domainValue!, childContainer, ownerOnly: true);
        if (!byDomain.HasSucceeded(out var byDomainValue)) return byDomain.PassUp<string>();
        if (!byDomainValue) return Result<string>.Succeeded(ownContainer);

        var own = LookupContainer(ownContainer);
        if (!own.HasSucceeded(out var ownValue)) return own.PassUp<string>();

        var byOwn = DeclaresKeyTo(ownValue!, childContainer, ownerOnly: false);
        if (!byOwn.HasSucceeded(out var byOwnValue)) return byOwn.PassUp<string>();
        if (byOwnValue)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildOwnerAmbiguous(_logger, childContainer, ownContainer, domainContainer));

        var binding = ConfigurationWriteScope.OwnerBinding(_logger, domainValue!, childContainer);
        if (!binding.HasSucceeded(out var bindingValue)) return binding.PassUp<string>();
        if (!ConfigurationWriteScope.HoldsDurableId(domainValue!, bindingValue!.Key))
            return Failure.From(
                DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.DomainChildNotDurable(_logger, childContainer, domainContainer, bindingValue.Key.KeyName));

        DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildOwnedByDomain(_logger, childContainer, domainContainer, ownContainer);
        return Result<string>.Succeeded(domainContainer);
    }

    // Whether the child container declares a key to the parent: any key, or only one it declares as its owner key.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result<bool> DeclaresKeyTo(IDataContainer parent, string childContainer, bool ownerOnly)
    {
        var referencing = parent.ReferencingKeys;
        if (!referencing.HasSucceeded(out var referencingValue)) return referencing.PassUp<bool>();

        return Result<bool>.Succeeded(referencingValue!.Any(binding =>
            string.Equals(binding.Owner.Name, childContainer, StringComparison.Ordinal) && binding.Key.KeyFields.Count > 0 && (!ownerOnly || binding.Key.IsOwner)));
    }

    // Whether a collection of this implementation's row hangs from the domain row a write reached it by; none is given below that row.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<bool> OwnedByDomain(string ownerContainer, DomainRow? domain, string childContainer)
    {
        if (domain is null)
            return Result<bool>.Succeeded(false);

        var holder = CascadeOwner(ownerContainer, domain.Container.Name, childContainer);
        return holder.HasSucceeded(out var holderValue)
            ? Result<bool>.Succeeded(string.Equals(holderValue, domain.Container.Name, StringComparison.Ordinal))
            : holder.PassUp<bool>();
    }

    // The row a collection is written under: the owner's, or the domain row's when the domain row owns the collection.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<(IDataContainer Container, IReadOnlyDictionary<string, object?> KeyValues)> Holder(
        Type ownerType, IChildCascadeDescriptor descriptor, IDataContainer ownerContainer, IReadOnlyDictionary<string, object?> ownerKeyValues, DomainRow? domain)
    {
        if (domain is null)
            return Result<(IDataContainer, IReadOnlyDictionary<string, object?>)>.Succeeded((ownerContainer, ownerKeyValues));

        var childName = ChildContainer(descriptor, ownerType.Name);
        if (!childName.HasSucceeded(out var childNameValue)) return childName.PassUp<(IDataContainer, IReadOnlyDictionary<string, object?>)>();

        var byDomain = OwnedByDomain(ownerContainer.Name, domain, childNameValue!);
        if (!byDomain.HasSucceeded(out var byDomainValue)) return byDomain.PassUp<(IDataContainer, IReadOnlyDictionary<string, object?>)>();

        return Result<(IDataContainer, IReadOnlyDictionary<string, object?>)>.Succeeded(
            byDomainValue ? (domain.Container, domain.KeyValues) : (ownerContainer, ownerKeyValues));
    }

    // The container and owner filter a read of one collection joins to: the owner's, or, for a collection of this implementation's row that the
    // domain row owns, the domain row the read reached the implementation row by, filtered on the same durable Id (FDW-9499).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<(string Container, OwnerFilter Filter)> HeldBy(string ownerContainer, OwnerFilter owner, string childContainer)
    {
        if (owner.Hop is not { } hop)
            return Result<(string, OwnerFilter)>.Succeeded((ownerContainer, owner));

        var holder = CascadeOwner(ownerContainer, hop.DomainContainer, childContainer);
        if (!holder.HasSucceeded(out var holderValue)) return holder.PassUp<(string, OwnerFilter)>();

        return string.Equals(holderValue, hop.DomainContainer, StringComparison.Ordinal)
            ? Result<(string, OwnerFilter)>.Succeeded((hop.DomainContainer, owner with { Hop = null }))
            : Result<(string, OwnerFilter)>.Succeeded((ownerContainer, owner));
    }

    // A container is found wherever the data store declares it: a child need not be in this provider's
    // path (transform.FieldMappingTransformation hangs from data.DataSetFieldMapping). A container is
    // found here by its name alone, so one name must be held in one path; none, or more than one, is a
    // failure, and the failure lists the paths (FDW-8880).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IDataContainer> LookupContainer(string containerName)
    {
        var gateway = Gateway();
        if (!gateway.HasSucceeded(out var gatewayValue)) return gateway.PassUp<IDataContainer>();

        var store = gatewayValue!.DataStores
            .FirstOrDefault(st => string.Equals(st.Name, DataStoreName, StringComparison.Ordinal));
        if (store is null)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.DataStoreNotFound(_logger, containerName, DataStoreName));

        var matches = store.Paths
            .SelectMany(p => p.Containers)
            .Where(c => string.Equals(c.Name, containerName, StringComparison.Ordinal))
            .ToList();
        if (matches.Count == 0)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ContainerNotFoundInStore(_logger, typeof(TConfiguration).Name, containerName, DataStoreName));
        if (matches.Count > 1)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ContainerDeclaredMoreThanOnce(_logger, containerName, DataStoreName, matches.Count, string.Join(", ", matches.Select(c => c.Parent.Name))));

        return Result<IDataContainer>.Succeeded(matches[0]);
    }

    // Reads and writes of a container target the path the store declares it in.
    private DataStoreTarget ContainerTarget(IDataContainer container) => new(DataStoreName, container.Parent.Name, container.Name);

    // Writes every child the record carries under the row whose key values the owner's write returned. For this implementation's own row the
    // domain row is given too: a collection the domain row owns is written under the domain row's key values instead (FDW-9499).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> CascadeCollections(
        IGenericConfiguration owner,
        IDataContainer ownerContainer,
        IReadOnlyDictionary<string, object?> ownerKeyValues,
        DomainRow? domain,
        ConfigurationWriteScope unit,
        CancellationToken ct)
    {
        // The read of this type fails without a mapper, so a write that went on without one would
        // report success while writing no children and retiring none of the old ones.
        var mapper = PocoMapperCollection.ByName(owner.GetType().Name);
        if (mapper == PocoMapperCollection.NotFound)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.CascadeMapperMissing(_logger, owner.GetType().Name, "save"));

        // A tree list holds members of their own, saved on their own; saving the parent does not rewrite them.
        var descriptors = mapper.CascadeChildren.Where(d => !ConfigurationTrees.IsTree(d, owner.GetType())).ToList();
        for (var c = 0; c < descriptors.Count; c++)
        {
            var holder = Holder(owner.GetType(), descriptors[c], ownerContainer, ownerKeyValues, domain);
            if (!holder.HasSucceeded(out var holderValue)) return holder.PassUp();
            var (holderContainer, holderKeyValues) = holderValue;

            var treatment = TreatmentOf(owner, descriptors[c], holderContainer);
            if (!treatment.HasSucceeded(out var treatmentValue)) return treatment.PassUp();

            var result = descriptors[c].IsPropertyCollection
                ? await SaveKvpChild(owner, descriptors[c], holderContainer, holderKeyValues, treatmentValue, unit, ct).ConfigureAwait(false)
                : await SaveListChildren(owner, descriptors[c], holderContainer, holderKeyValues, treatmentValue, unit, ct).ConfigureAwait(false);
            if (!result.IsSuccess) return result;
        }

        return Result.Succeeded();
    }

    // How a save treats one child collection. A collection whose container hangs from the owner's row is retired with the replaced version and
    // written again, and has no mode. A collection whose container hangs from the owner's durable Id outlives the owner's versions, so it
    // declares how a save treats it (FDW-4240): there is no default, and one that declares none, or one the modes do not know, is refused.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IChildCascadeMode?> TreatmentOf(IGenericConfiguration owner, IChildCascadeDescriptor descriptor, IDataContainer ownerContainer)
    {
        var ownerType = owner.GetType();
        var holds = HoldsDurableId(ownerType, descriptor, ownerContainer, NothingToSave(owner, descriptor));
        if (!holds.HasSucceeded(out var holdsValue)) return holds.PassUp<IChildCascadeMode?>();
        if (!holdsValue.Durable) return Result<IChildCascadeMode?>.NoValue();

        if (string.IsNullOrEmpty(descriptor.CascadeModeName))
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildCascadeModeNotDeclared(_logger, ownerType.Name, descriptor.BoundPropertyName, holdsValue.Container));

        var mode = ChildCascadeModes.ByName(descriptor.CascadeModeName);
        return ReferenceEquals(mode, ChildCascadeModes.NotFound)
            ? Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildCascadeModeUnknown(_logger, ownerType.Name, descriptor.BoundPropertyName, descriptor.CascadeModeName))
            : Result<IChildCascadeMode?>.Succeeded(mode);
    }

    // Whether a collection's container hangs from the owner's durable Id, and the container it is written to. A container that declares no link to
    // its owner can hold no children, so an empty collection of it has nothing to write or retire and is not an error; a collection with rows is.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<(bool Durable, string Container)> HoldsDurableId(
        Type ownerType, IChildCascadeDescriptor descriptor, IDataContainer ownerContainer, bool nothingToSave)
    {
        var childName = ChildContainer(descriptor, ownerType.Name);
        if (!childName.HasSucceeded(out var childNameValue)) return childName.PassUp<(bool, string)>();

        var binding = ConfigurationWriteScope.OwnerBinding(_logger, ownerContainer, childNameValue!);
        if (binding.IsCancelled) return binding.PassUp<(bool, string)>();

        if (!binding.HasSucceeded(out var bindingValue))
            return nothingToSave
                ? Result<(bool, string)>.Succeeded((false, childNameValue!))
                : binding.PassUp<(bool, string)>();

        return Result<(bool, string)>.Succeeded((ConfigurationWriteScope.HoldsDurableId(ownerContainer, bindingValue!.Key), childNameValue!));
    }

    // Whether the owner carries no row of a collection: unset, or empty.
    private static bool NothingToSave(IGenericConfiguration owner, IChildCascadeDescriptor descriptor)
        => descriptor.IsPropertyCollection
            ? descriptor.ReadDictionary(owner) is not { Count: > 0 }
            : descriptor.GetCollection(owner) is not IEnumerable items || !items.Cast<object>().Any();

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> SaveListChildren(
        IGenericConfiguration owner,
        IChildCascadeDescriptor descriptor,
        IDataContainer ownerContainer,
        IReadOnlyDictionary<string, object?> ownerKeyValues,
        IChildCascadeMode? mode,
        ConfigurationWriteScope unit,
        CancellationToken ct)
    {
        if (descriptor.GetCollection(owner) is not System.Collections.IEnumerable items)
            return Result.Succeeded();

        var children = ConfigurationChildren(owner, items);

        // Only a collection that declares its list the full set retires the children the list no longer carries, and it does so BEFORE the list is
        // written (FDW-4363): a child the caller lists again under a new Id replaces its predecessor, and a unique key on what names the child
        // (a role and its permission) refuses the new row while the old one is still current. The Ids are known up front, and both steps run in
        // the one unit, so a save that fails part way leaves nothing retired.
        if (mode is { RetiresAbsentChildren: true })
        {
            var retired = await RetireAbsent(owner, descriptor, ownerContainer, ownerKeyValues, [.. children.Select(child => child.Id)], unit, ct).ConfigureAwait(false);
            if (!retired.IsSuccess) return retired;
        }

        foreach (var childCfg in children)
        {
            var itemResult = await SaveOneChild(childCfg, ownerContainer, ownerKeyValues, mode is not null, unit, ct).ConfigureAwait(false);
            if (!itemResult.IsSuccess) return itemResult;
        }

        return Result.Succeeded();
    }

    // The items of a child collection that are configurations. Why one that is not is logged rather than skipped quietly: a type-test `continue`
    // treats "did not match" as "nothing to do", so the row is dropped and NOTHING reports it -- not the build, not the save result, not an audit
    // trail. That silence is why the Workspace children were discarded unnoticed. A skip at least leaves evidence.
    private List<IGenericConfiguration> ConfigurationChildren(IGenericConfiguration owner, System.Collections.IEnumerable items)
    {
        var children = new List<IGenericConfiguration>();
        foreach (var item in items)
        {
            if (item is IGenericConfiguration childCfg)
            {
                children.Add(childCfg);
                continue;
            }

            DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildSkippedNotConfiguration(
                _logger, owner.GetType().Name, item?.GetType().Name ?? LogPlaceholders.NullName);
        }

        return children;
    }

    // Retires, under the owner's durable Id, the current children the saved list does not carry, then their own children.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RetireAbsent(
        IGenericConfiguration owner,
        IChildCascadeDescriptor descriptor,
        IDataContainer ownerContainer,
        IReadOnlyDictionary<string, object?> ownerKeyValues,
        IReadOnlyList<Guid> kept,
        ConfigurationWriteScope unit,
        CancellationToken ct)
    {
        var childName = ChildContainer(descriptor, owner.GetType().Name);
        if (!childName.HasSucceeded(out var childNameValue)) return childName.PassUp();

        var child = LookupContainer(childNameValue!);
        if (!child.HasSucceeded(out var childValue)) return child.PassUp();

        var logical = ConfigurationKeys.FieldOf(childValue!.Keys, "Logical");
        if (logical is null)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildLogicalKeyNotDeclared(_logger, childNameValue!));

        var foreignKey = unit.ForeignKeyValues(ownerContainer, childNameValue!, ownerKeyValues);
        if (!foreignKey.HasSucceeded(out var foreignKeyValue)) return foreignKey.PassUp();

        var current = await unit.Read<IEnumerable<Dictionary<string, object?>>>(
            CurrentChildren(childValue!, foreignKeyValue!), ContainerTarget(childValue!), ct).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue) || currentValue is null) return current.PassUp();

        var absent = currentValue.Select(row => row.TryGetValue(logical, out var id) ? id : null).OfType<Guid>().Where(id => !kept.Contains(id)).ToList();
        foreach (var childId in absent)
        {
            var retired = await RetireAbsentOne(descriptor, childValue!, logical, childId, foreignKeyValue!, unit, ct).ConfigureAwait(false);
            if (!retired.IsSuccess) return retired;
        }

        DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.AbsentChildrenRetired(
            _logger, childNameValue!, ConfigurationWriteScope.Describe(foreignKeyValue!), absent.Count);
        return Result.Succeeded();
    }

    // Retires one child by its own Id under the owner's Id, then the children that hang from it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RetireAbsentOne(
        IChildCascadeDescriptor descriptor,
        IDataContainer child,
        string logical,
        Guid childId,
        IReadOnlyDictionary<string, object?> foreignKey,
        ConfigurationWriteScope unit,
        CancellationToken ct)
    {
        var match = new Dictionary<string, object?>(foreignKey, StringComparer.Ordinal) { [logical] = childId };
        var result = await unit.Write(new ConfigurationRetireCommand(match, markDeleted: false), ContainerTarget(child), ct).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue)) return result.PassUp();

        unit.Removals?.Retired(descriptor.ChildType, childId);
        return await RetireCollections(descriptor.ChildType, child, resultValue!.Retired, markDeleted: false, null, unit, ct).ConfigureAwait(false);
    }

    // What follows the retire of one owner's children: they are recorded for a provider that observes them, then their own children are retired.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> FollowRetired(
        Type childType, IDataContainer child, IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, bool markDeleted,
        ConfigurationWriteScope unit, CancellationToken ct)
    {
        var recorded = RecordRetired(childType, child, rows, unit);
        return recorded.IsSuccess
            ? await RetireCollections(childType, child, rows, markDeleted, null, unit, ct).ConfigureAwait(false)
            : recorded;
    }

    // Records, for a write whose provider observes the child's type, the durable Id of each row a retire answered (FDW-8006). A row that answers
    // none fails the write: a removal that cannot be told is not one that did not happen.
    [ReturnsResultCodes(21070)]
    private Result RecordRetired(
        Type childType, IDataContainer child, IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, ConfigurationWriteScope unit)
    {
        if (unit.Removals is not { } removals || !removals.Observes(childType))
            return Result.Succeeded();

        var logical = ConfigurationKeys.FieldOf(child.Keys, "Logical");
        foreach (var row in rows)
        {
            if (logical is null || !row.TryGetValue(logical, out var value) || value is not Guid childId)
                return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ObservedChildIdNotAnswered(_logger, child.Name));

            removals.Retired(childType, childId);
        }

        return Result.Succeeded();
    }

    // The current, undeleted rows of a child container that hang from one owner.
    private IDataCommand CurrentChildren(IDataContainer child, IReadOnlyDictionary<string, object?> foreignKey)
    {
        var query = new QueryCommandBuilder<Dictionary<string, object?>>(DataStoreName, child.Parent.Name, child.Name);
        foreach (var field in foreignKey)
            query = query.Where(field.Key, field.Value);

        return query.Where("IsCurrent", true).Where("IsDeleted", false).Build().Command;
    }

    // Saves a single composed child via its per-type ConfigurationCommand, looked up by config-TYPE
    // identity with no reflection, with the Foreign key its container declares to the owner's container
    // filled from the owner's key values; then its own children under the key values its write returns.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> SaveOneChild(
        IGenericConfiguration childCfg,
        IDataContainer ownerContainer,
        IReadOnlyDictionary<string, object?> ownerKeyValues,
        bool replacesCurrent,
        ConfigurationWriteScope unit,
        CancellationToken ct)
    {
        var validated = ConfigurationValidatorRunner.Validate(childCfg, _logger);
        if (!validated.IsSuccess) return validated;

        var command = ChildCommand(childCfg.GetType());
        if (command is null)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.NoChildCommandForType(_logger, typeof(TConfiguration).Name, childCfg.GetType().Name));

        var childContainer = LookupContainer(command.ContainerName);
        if (!childContainer.HasSucceeded(out var childContainerValue)) return childContainer.PassUp();

        var foreignKey = unit.ForeignKeyValues(ownerContainer, command.ContainerName, ownerKeyValues);
        if (!foreignKey.HasSucceeded(out var foreignKeyValue)) return foreignKey.PassUp();

        if (childCfg.Id == Guid.Empty)
            childCfg.Id = Guid.CreateVersion7();

        // A child under the owner's durable Id replaces its own current version (matched on its Id), because the owner's versions do not
        // retire it; a child under the owner's row replaces nothing, because the replaced version's children were retired with it.
        var write = replacesCurrent
            ? command.Create(DataStoreName, childContainerValue!.Parent.Name, childCfg, foreignKeyValue!)
            : command.Insert(DataStoreName, childContainerValue!.Parent.Name, childCfg, foreignKeyValue!);
        var written = await unit.Write(write, ContainerTarget(childContainerValue!), ct).ConfigureAwait(false);
        if (!written.HasSucceeded(out var writtenValue)) return written.PassUp();
        if (writtenValue?.Written is not { } keys)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.WriteReturnedNoRow(_logger, command.ContainerName));

        unit.Removals?.Wrote(childCfg.GetType(), childCfg.Id);
        DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildWritten(
            _logger, childCfg.GetType().Name, command.ContainerName, ownerContainer.Name, ConfigurationWriteScope.Describe(foreignKeyValue!));

        // The version of the child this write replaced keeps its rows: they are closed with it, as the implementation row's are (FDW-9855), or they
        // stay current and a unique index on their Id refuses the ones written under the new row. An insert replaces none.
        var closed = await RetireCollections(childCfg.GetType(), childContainerValue!, writtenValue.Retired, markDeleted: false, null, unit, ct).ConfigureAwait(false);
        if (!closed.IsSuccess) return closed;

        return await CascadeCollections(childCfg, childContainerValue!, keys, null, unit, ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> SaveKvpChild(
        IGenericConfiguration owner,
        IChildCascadeDescriptor descriptor,
        IDataContainer ownerContainer,
        IReadOnlyDictionary<string, object?> ownerKeyValues,
        IChildCascadeMode? mode,
        ConfigurationWriteScope unit,
        CancellationToken ct)
    {
        var bag = descriptor.ReadDictionary(owner);
        if (bag is null || bag.Count == 0)
            return Result.Succeeded();

        var childContainer = ChildContainer(descriptor, owner.GetType().Name);
        if (!childContainer.HasSucceeded(out var childContainerValue)) return childContainer.PassUp();

        var foreignKey = unit.ForeignKeyValues(ownerContainer, childContainerValue!, ownerKeyValues);
        if (!foreignKey.HasSucceeded(out var foreignKeyValue)) return foreignKey.PassUp();

        var container = LookupContainer(childContainerValue!);
        if (!container.HasSucceeded(out var containerValue)) return container.PassUp();

        var target = ContainerTarget(containerValue!);
        if (mode is { RetiresAbsentChildren: true })
        {
            // The bag is the full set and its rows are not versioned one by one: those the owner's Id holds are closed and the bag written again.
            var closed = await unit.Write(new ConfigurationRetireCommand(foreignKeyValue!, markDeleted: false), target, ct).ConfigureAwait(false);
            if (!closed.HasSucceeded(out _)) return closed.PassUp();
        }

        foreach (var entry in bag)
        {
            var result = await unit.Write(
                new ConfigurationSaveCommand<KeyValueRow>(new KeyValueRow { Name = entry.Key, Value = entry.Value }, foreignKeyValue!, replacesCurrent: false),
                target, ct).ConfigureAwait(false);
            if (!result.HasSucceeded(out _)) return result.PassUp();
        }

        DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.KvpChildSaved(
            _logger, owner.GetType().Name, childContainerValue!, bag.Count);
        return Result.Succeeded();
    }

    // Retires, under each retired owner row, the rows of every child container the owner's type carries,
    // marking them deleted, then those rows' own children in turn.
    // Retires the children of the owners retired. For this implementation's own rows the domain row is given too: a collection the domain row
    // owns hangs from its durable Id, so a replaced version keeps it and only a delete of the member retires it (FDW-9499).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RetireCollections(
        Type ownerType,
        IDataContainer ownerContainer,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> retiredOwners,
        bool markDeleted,
        DomainRow? domain,
        ConfigurationWriteScope unit,
        CancellationToken ct)
    {
        if (retiredOwners.Count == 0)
            return Result.Succeeded();

        var mapper = PocoMapperCollection.ByName(ownerType.Name);
        if (mapper == PocoMapperCollection.NotFound)
            return Failure.From(DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.CascadeMapperMissing(_logger, ownerType.Name, "retire"));

        // A tree list holds members of their own; retiring the parent retires its own rows, not theirs.
        var descriptors = mapper.CascadeChildren.Where(d => !ConfigurationTrees.IsTree(d, ownerType)).ToList();
        for (var c = 0; c < descriptors.Count; c++)
        {
            var childContainer = ChildContainer(descriptors[c], ownerType.Name);
            if (!childContainer.HasSucceeded(out var childContainerValue)) return childContainer.PassUp();

            var byDomain = OwnedByDomain(ownerContainer.Name, domain, childContainerValue!);
            if (!byDomain.HasSucceeded(out var byDomainValue)) return byDomain.PassUp();

            var retired = byDomainValue && domain is { } owning
                ? await RetireUnder(descriptors[c], childContainerValue!, owning.Container, [owning.KeyValues], markDeleted, unit, ct).ConfigureAwait(false)
                : await RetireUnder(descriptors[c], childContainerValue!, ownerContainer, retiredOwners, markDeleted, unit, ct).ConfigureAwait(false);
            if (!retired.IsSuccess) return retired;
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RetireUnder(
        IChildCascadeDescriptor descriptor,
        string childContainerName,
        IDataContainer ownerContainer,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> retiredOwners,
        bool markDeleted,
        ConfigurationWriteScope unit,
        CancellationToken ct)
    {
        var childContainer = LookupContainer(childContainerName);
        if (!childContainer.HasSucceeded(out var childContainerValue)) return childContainer.PassUp();

        // Rows that hang from the owner's durable Id are not the replaced version's: a replace leaves them current, and the save that
        // follows treats them by the mode their collection declares. Only a delete of the owner retires them (FDW-4240).
        var binding = ConfigurationWriteScope.OwnerBinding(_logger, ownerContainer, childContainerName);
        if (!binding.HasSucceeded(out var bindingValue)) return binding.PassUp();
        if (!markDeleted && ConfigurationWriteScope.HoldsDurableId(ownerContainer, bindingValue!.Key))
        {
            DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildrenKeptUnderDurableId(_logger, childContainerName, ownerContainer.Name);
            return Result.Succeeded();
        }

        foreach (var owner in retiredOwners)
        {
            var foreignKey = unit.ForeignKeyValues(ownerContainer, childContainerName, owner);
            if (!foreignKey.HasSucceeded(out var foreignKeyValue)) return foreignKey.PassUp();

            var retired = await unit.Write(
                new ConfigurationRetireCommand(foreignKeyValue!, markDeleted),
                ContainerTarget(childContainerValue!), ct).ConfigureAwait(false);
            if (!retired.HasSucceeded(out var retiredValue)) return retired.PassUp();

            DefaultConfigurationProviderLog<ImplementationProviderBase<TConfiguration, TContract>>.ChildrenRetired(
                _logger, childContainerName, ownerContainer.Name, ConfigurationWriteScope.Describe(foreignKeyValue!), retiredValue!.Retired.Count, markDeleted);

            if (descriptor.IsPropertyCollection) continue;
            var followed = await FollowRetired(descriptor.ChildType, childContainerValue!, retiredValue.Retired, markDeleted, unit, ct).ConfigureAwait(false);
            if (!followed.IsSuccess) return followed;
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IConfigurationGateway> Gateway() => _gatewayProvider.Get(DataStoreName);

    private DataStoreTarget Target => new(DataStoreName, PathName, _commands.TableName);
}
