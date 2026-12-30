using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Configuration;

/// <summary>
/// Loads the child collections of a set of owner rows, one statement for each child table at each level, whatever the number of owners.
/// </summary>
/// <remarks>
/// <para>
/// The cascade used to read one owner at a time: a statement for each child collection of each row, and again for each row of those
/// collections that has collections of its own. A list of a few thousand rows took minutes (FDW-3906). Here the owners' physical keys go in one
/// <c>IN</c> condition on the child's Foreign key, the rows come back as the columns the store returned, and each is built into its record through
/// the mapper's coercing reader and handed to the owner whose key it holds. The same chunk of keys is the most one statement carries
/// (<see cref="IConfigurationGatewayProvider.KeyChunkSize"/>); a larger set is read in chunks.
/// </para>
/// <para>
/// What a level is, which rows are current, and the depth-first rule are the single-owner cascade's: a collection goes to its owner whole, grandchildren
/// first, so no reader sees it half built.
/// </para>
/// </remarks>
internal sealed class ChildSetLoader
{
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly Func<string> _dataStoreName;
    private readonly ILogger<ChildSetLoader> _logger;
    private readonly Func<string, Result<IDataContainer>> _lookupContainer;
    private readonly Func<string, string, Result<(string ChildColumn, string OwnerColumn)>> _foreignKeyToOwner;
    private readonly Func<IChildCascadeDescriptor, string, Result<string>> _childContainer;
    private readonly Func<string, string, string, Result<string>> _cascadeOwner;

    /// <summary>Initializes a new instance of the <see cref="ChildSetLoader"/> class.</summary>
    /// <param name="gateways">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">Reads the configuration connection the rows live on, when a child is read.</param>
    /// <param name="logger">The logger a read is traced through.</param>
    /// <param name="lookupContainer">Finds a container by name in the data store's configuration.</param>
    /// <param name="foreignKeyToOwner">Finds the Foreign key a child container declares to its owner container.</param>
    /// <param name="childContainer">Finds the container a child collection's rows live in.</param>
    /// <param name="cascadeOwner">Says which container a child collection of an implementation row hangs from: the implementation's or its domain's (FDW-9499).</param>
    internal ChildSetLoader(
        IConfigurationGatewayProvider gateways,
        Func<string> dataStoreName,
        ILogger<ChildSetLoader> logger,
        Func<string, Result<IDataContainer>> lookupContainer,
        Func<string, string, Result<(string ChildColumn, string OwnerColumn)>> foreignKeyToOwner,
        Func<IChildCascadeDescriptor, string, Result<string>> childContainer,
        Func<string, string, string, Result<string>> cascadeOwner)
    {
        _gateways = gateways;
        _dataStoreName = dataStoreName;
        _logger = logger;
        _lookupContainer = lookupContainer;
        _foreignKeyToOwner = foreignKeyToOwner;
        _childContainer = childContainer;
        _cascadeOwner = cascadeOwner;
    }

    private sealed record ChildPlan(string ChildName, IDataContainer Child, string ChildColumn, string OwnerColumn, string? OwnerPhysical, bool ByDomain);

    private sealed record KeyedOwner(object Value, ConfigurationSetOwner Owner);

    // What a narrowing asks of a read of one collection: a condition to add to the read, none, or a narrowing no row can satisfy (so nothing is read).
    private sealed record NarrowingRead(FilterCondition? Condition, bool HoldsNothing)
    {
        public static NarrowingRead Unnarrowed { get; } = new(null, false);

        public static NarrowingRead Nothing { get; } = new(null, true);
    }

    /// <summary>Loads every child collection of every owner, to the given levels.</summary>
    /// <param name="owners">The owners; all are records of one type, in one container.</param>
    /// <param name="ownerMapper">The owners' mapper, which lists their child collections.</param>
    /// <param name="ownerContainer">The container the owners live in.</param>
    /// <param name="levels">How many hops down the cascade to load; at zero the owners are left as they are.</param>
    /// <param name="narrowing">Which rows of one kind of child collection to read, or none to read them all (FDW-4328).</param>
    /// <param name="domainContainer">
    /// The domain container above implementation owners, whose rows a child collection may hang from instead (FDW-9499); none for owners further
    /// down the cascade.
    /// </param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or the failure of the first collection that could not be loaded.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result> Load(
        IReadOnlyList<ConfigurationSetOwner> owners, IPocoMapper ownerMapper, string ownerContainer, int levels, ChildNarrowing? narrowing, string? domainContainer,
        CancellationToken cancellationToken)
    {
        if (owners.Count == 0 || levels <= 0)
            return Result.Succeeded();

        // A list of the owner's own type is a tree, attached by the domain provider (see ConfigurationTrees); it is not a child table.
        var ownerType = owners[0].Row.GetType();
        foreach (var descriptor in ownerMapper.CascadeChildren.Where(d => !ConfigurationTrees.IsTree(d, ownerType)))
        {
            var loaded = await LoadChild(owners, ownerMapper, ownerContainer, descriptor, levels, narrowing, domainContainer, cancellationToken).ConfigureAwait(false);
            if (!loaded.IsSuccess)
                return loaded;
        }

        return Result.Succeeded();
    }

    /// <summary>Builds the records of a container's rows through the mapper's coercing reader, in the rows' order.</summary>
    /// <param name="mapper">The mapper of the record the container holds.</param>
    /// <param name="container">The container the rows were read from.</param>
    /// <param name="rows">The rows.</param>
    /// <returns>One record for each row, or the failure of the first row that could not be built.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    [ReturnsResultCodeRange(60000, 69999)]
    internal Result<List<object>> Materialize(IPocoMapper mapper, IDataContainer container, IReadOnlyList<ConfigurationRow> rows)
    {
        var items = new List<object>(rows.Count);
        using var reader = new RecordDictionaryReader(rows.Select(row => row.Columns).ToList());
        while (reader.Read())
        {
            var built = mapper.MapFromReader(reader, container, _logger);
            if (!built.HasSucceeded(out var builtValue))
                return built.PassUp<List<object>>();

            if (builtValue is null)
                return Failure.From(DefaultConfigurationProviderLog<ChildSetLoader>.SetRowNotBuilt(_logger, container.Name));

            items.Add(builtValue);
        }

        return Result<List<object>>.Succeeded(items);
    }

    /// <summary>The text a key is compared by: the same for the key in an owner and in the column of a child that holds it.</summary>
    /// <param name="value">The key as the store returned it.</param>
    /// <returns>The key as text, in the invariant culture.</returns>
    internal static string KeyText(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> LoadChild(
        IReadOnlyList<ConfigurationSetOwner> owners,
        IPocoMapper ownerMapper,
        string ownerContainer,
        IChildCascadeDescriptor descriptor,
        int levels,
        ChildNarrowing? narrowing,
        string? domainContainer,
        CancellationToken cancellationToken)
    {
        var ownerTypeName = owners[0].Row.GetType().Name;
        var plan = Plan(ownerTypeName, ownerContainer, descriptor, domainContainer);
        if (!plan.HasSucceeded(out var planValue))
            return plan.PassUp();

        var keyed = KeyOwners(owners, ownerMapper, ownerContainer, planValue!);
        if (!keyed.HasSucceeded(out var keyedValue))
            return keyed.PassUp();

        var narrowed = await NarrowingCondition(descriptor, planValue!, NarrowingFor(descriptor, narrowing), cancellationToken).ConfigureAwait(false);
        if (!narrowed.HasSucceeded(out var narrowedValue))
            return narrowed.PassUp();

        var rows = await Read(planValue!, keyedValue!, narrowedValue!, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue))
            return rows.PassUp();

        return descriptor.IsPropertyCollection
            ? Dictionaries(descriptor, keyedValue!, rowsValue!, planValue!)
            : await Lists(descriptor, keyedValue!, rowsValue!, planValue!, ownerTypeName, levels, narrowing, cancellationToken).ConfigureAwait(false);
    }

    // The narrowing that applies to this collection: the caller's, when it names the kind of row this collection holds, and none otherwise (FDW-4328).
    private static ChildNarrowing? NarrowingFor(IChildCascadeDescriptor descriptor, ChildNarrowing? narrowing)
        => narrowing is not null && !descriptor.IsPropertyCollection && descriptor.ChildType == narrowing.ChildType ? narrowing : null;

    // The condition a narrowing puts on the rows of this collection: none without one; on a column of the rows themselves, or, when the narrowing is on a collection the rows
    // hold, on the key those held rows hang from (FDW-9984). The held rows are read first, by their own column, and the rows of this collection are those they hang from.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<NarrowingRead>> NarrowingCondition(
        IChildCascadeDescriptor descriptor, ChildPlan plan, ChildNarrowing? narrowing, CancellationToken cancellationToken)
    {
        if (narrowing is null)
            return Result<NarrowingRead>.Succeeded(NarrowingRead.Unnarrowed);

        var values = narrowing.Values.Cast<object>().ToList();
        if (narrowing.HeldType is null)
            return Result<NarrowingRead>.Succeeded(new NarrowingRead(
                new FilterCondition { PropertyName = narrowing.Property, Operator = FilterOperators.ByName("In"), Value = values }, false));

        var childMapper = PocoMapperCollection.ByName(descriptor.ChildTypeName);
        if (childMapper == PocoMapperCollection.NotFound)
            return Failure.From(DefaultConfigurationProviderLog<ChildSetLoader>.ChildMapperMissing(_logger, descriptor.ChildTypeName, descriptor.ChildTypeName));

        var held = childMapper.CascadeChildren.FirstOrDefault(candidate => !candidate.IsPropertyCollection && candidate.ChildType == narrowing.HeldType);
        if (held is null)
            return Failure.From(DefaultConfigurationProviderLog<ChildSetLoader>.NarrowingHeldTypeNotHeld(_logger, descriptor.ChildTypeName, narrowing.HeldType.Name));

        var heldPlan = Plan(descriptor.ChildTypeName, plan.ChildName, held, null);
        if (!heldPlan.HasSucceeded(out var heldPlanValue) || heldPlanValue is null)
            return heldPlan.PassUp<NarrowingRead>();

        var reader = new ConfigurationRowReader(_gateways, _dataStoreName(), heldPlanValue.Child.Parent.Name, heldPlanValue.Child.Name, _logger.ForOwner<ConfigurationRowReader>());
        var heldRows = await reader.All(
            new FilterCondition { PropertyName = narrowing.Property, Operator = FilterOperators.ByName("In"), Value = values }, cancellationToken).ConfigureAwait(false);
        if (!heldRows.HasSucceeded(out var heldRowsValue) || heldRowsValue is null)
            return heldRows.PassUp<NarrowingRead>();

        var owners = heldRowsValue
            .Select(row => row.Columns.TryGetValue(heldPlanValue.ChildColumn, out var owner) && owner is not null and not DBNull ? owner : null)
            .OfType<object>()
            .Distinct()
            .ToList();
        return Result<NarrowingRead>.Succeeded(owners.Count == 0
            ? NarrowingRead.Nothing
            : new NarrowingRead(new FilterCondition { PropertyName = heldPlanValue.OwnerColumn, Operator = FilterOperators.ByName("In"), Value = owners }, false));
    }

    // Where a child collection lives and how it hangs from its owner: its container, the Foreign key it declares to the owner's container, and
    // the owner's physical key field (the one the Foreign key holds when it holds the row's own key and not its durable Id). A collection of an
    // implementation row may hang from the domain row above it instead, by the domain's durable Id (FDW-9499); its plan joins to the domain container.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<ChildPlan> Plan(string ownerTypeName, string ownerContainer, IChildCascadeDescriptor descriptor, string? domainContainer)
    {
        var childName = _childContainer(descriptor, ownerTypeName);
        if (!childName.HasSucceeded(out var childNameValue))
            return childName.PassUp<ChildPlan>();

        if (domainContainer is not null)
        {
            var holder = _cascadeOwner(ownerContainer, domainContainer, childNameValue!);
            if (!holder.HasSucceeded(out var holderValue))
                return holder.PassUp<ChildPlan>();

            ownerContainer = holderValue!;
        }

        var byDomain = domainContainer is not null && string.Equals(ownerContainer, domainContainer, StringComparison.Ordinal);
        var join = _foreignKeyToOwner(ownerContainer, childNameValue!);
        if (!join.HasSucceeded(out var joinValue))
            return join.PassUp<ChildPlan>();

        var child = _lookupContainer(childNameValue!);
        if (!child.HasSucceeded(out var childValue))
            return child.PassUp<ChildPlan>();

        var owner = _lookupContainer(ownerContainer);
        if (!owner.HasSucceeded(out var ownerValue))
            return owner.PassUp<ChildPlan>();

        return Result<ChildPlan>.Succeeded(new ChildPlan(
            childNameValue!, childValue!, joinValue.ChildColumn, joinValue.OwnerColumn, ConfigurationKeys.FieldOf(ownerValue!.Keys, "Physical"), byDomain));
    }

    // Each owner under the key its children's Foreign key holds. Two owners under one key would hand a child to both.
    [ReturnsResultCodes(61098, 91719)]
    private Result<Dictionary<string, KeyedOwner>> KeyOwners(
        IReadOnlyList<ConfigurationSetOwner> owners, IPocoMapper ownerMapper, string ownerContainer, ChildPlan plan)
    {
        var keyed = new Dictionary<string, KeyedOwner>(StringComparer.Ordinal);
        foreach (var owner in owners)
        {
            var value = OwnerValue(owner, ownerMapper, plan);
            if (value is null)
                return Failure.From(DefaultConfigurationProviderLog<ChildSetLoader>.OwnerLogicalKeyMissing(_logger, owner.Row.GetType().Name, ownerContainer, plan.OwnerColumn));

            if (!keyed.TryAdd(KeyText(value), new KeyedOwner(value, owner)))
                return Failure.From(DefaultConfigurationProviderLog<ChildSetLoader>.SetOwnerKeyRepeated(_logger, ownerContainer, KeyText(value)));
        }

        return Result<Dictionary<string, KeyedOwner>>.Succeeded(keyed);
    }

    private static object? OwnerValue(ConfigurationSetOwner owner, IPocoMapper ownerMapper, ChildPlan plan)
    {
        // A collection owned by the domain row holds the domain's durable Id, which the set read carried with each implementation row (FDW-9499).
        if (plan.ByDomain)
            return owner.DomainId;

        if (string.Equals(plan.OwnerColumn, plan.OwnerPhysical, StringComparison.Ordinal))
            return owner.RowId;

        return ownerMapper.MapToParameters(owner.Row).TryGetValue(plan.OwnerColumn, out var value) ? value : null;
    }

    // The current rows whose Foreign key holds one of the owners' keys, a chunk of keys to a statement.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<ConfigurationRow>>> Read(
        ChildPlan plan, Dictionary<string, KeyedOwner> keyed, NarrowingRead narrowing, CancellationToken cancellationToken)
    {
        if (narrowing.HoldsNothing)
            return Result<List<ConfigurationRow>>.Succeeded([]);

        if (_gateways.KeyChunkSize < 1)
            return Failure.From(DefaultConfigurationProviderLog<ChildSetLoader>.KeyChunkSizeNotStated(_logger, plan.ChildName, _gateways.KeyChunkSize));

        var reader = new ConfigurationRowReader(_gateways, _dataStoreName(), plan.Child.Parent.Name, plan.Child.Name, _logger.ForOwner<ConfigurationRowReader>());
        var rows = new List<ConfigurationRow>();
        foreach (var chunk in keyed.Values.Select(entry => entry.Value).Chunk(_gateways.KeyChunkSize))
        {
            var owned = new FilterCondition { PropertyName = plan.ChildColumn, Operator = FilterOperators.ByName("In"), Value = chunk.ToList() };
            var read = await reader.All(
                narrowing.Condition is null
                    ? owned
                    : new FilterGroup { Operator = LogicalOperator.And, Nodes = [owned, narrowing.Condition] },
                cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue))
                return read.PassUp<List<ConfigurationRow>>();

            rows.AddRange(readValue!);
        }

        DefaultConfigurationProviderLog<ChildSetLoader>.SetChildrenRead(_logger, plan.ChildName, keyed.Count, rows.Count);
        return Result<List<ConfigurationRow>>.Succeeded(rows);
    }

    // The key of the owner a child row hangs from, as text.
    [ReturnsResultCodes(91720)]
    private Result<string> OwnerKeyOf(ConfigurationRow row, ChildPlan plan)
        => row.Columns.TryGetValue(plan.ChildColumn, out var value) && value is not null and not DBNull
            ? Result<string>.Succeeded(KeyText(value))
            : Failure.From(DefaultConfigurationProviderLog<ChildSetLoader>.SetChildKeyUnreadable(_logger, plan.ChildName, plan.ChildColumn));

    // A name/value collection: the rows of an owner become its dictionary. An owner with no rows gets an empty one, as a single-owner read gives.
    [ReturnsResultCodeRange(91720, 91721)]
    [ReturnsResultCodes(90002, 91010)]
    private Result Dictionaries(
        IChildCascadeDescriptor descriptor, Dictionary<string, KeyedOwner> keyed, List<ConfigurationRow> rows, ChildPlan plan)
    {
        var bags = keyed.Keys.ToDictionary(key => key, _ => new Dictionary<string, string?>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var key = OwnerKeyOf(row, plan);
            if (!key.HasSucceeded(out var keyValue))
                return key.PassUp();

            if (!bags.TryGetValue(keyValue!, out var bag))
                return Failure.From(DefaultConfigurationProviderLog<ChildSetLoader>.SetChildOrphaned(_logger, plan.ChildName, keyValue!));

            if (row.Text("Name") is { Length: > 0 } name)
                bag[name] = row.Text("Value");
        }

        foreach (var entry in keyed)
            descriptor.FillDictionary(entry.Value.Owner.Row, bags[entry.Key]);

        return Result.Succeeded();
    }

    // A typed list: the rows are built into records, the records' own collections are loaded (depth first), then each owner takes its list whole.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Lists(
        IChildCascadeDescriptor descriptor,
        Dictionary<string, KeyedOwner> keyed,
        List<ConfigurationRow> rows,
        ChildPlan plan,
        string ownerTypeName,
        int levels,
        ChildNarrowing? narrowing,
        CancellationToken cancellationToken)
    {
        var childMapper = PocoMapperCollection.ByName(descriptor.ChildTypeName);
        if (childMapper == PocoMapperCollection.NotFound)
            return Failure.From(DefaultConfigurationProviderLog<ChildSetLoader>.ChildMapperMissing(_logger, descriptor.ChildTypeName, ownerTypeName));

        var items = Materialize(childMapper, plan.Child, rows);
        if (!items.HasSucceeded(out var itemsValue))
            return items.PassUp();

        var grouped = Group(keyed, rows, itemsValue!, plan);
        if (!grouped.HasSucceeded(out var groupedValue))
            return grouped.PassUp();

        var deeper = await LoadGrandchildren(childMapper, descriptor, plan, rows, itemsValue!, levels - 1, narrowing, cancellationToken).ConfigureAwait(false);
        if (!deeper.IsSuccess)
            return deeper;

        foreach (var entry in keyed)
        {
            var list = childMapper.CreateList();
            foreach (var item in groupedValue![entry.Key])
                list.Add(item);

            descriptor.SetCollection(entry.Value.Owner.Row, list);
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(91720, 91721)]
    [ReturnsResultCodes(91010)]
    private Result<Dictionary<string, List<object>>> Group(
        Dictionary<string, KeyedOwner> keyed, List<ConfigurationRow> rows, List<object> items, ChildPlan plan)
    {
        var grouped = keyed.Keys.ToDictionary(key => key, _ => new List<object>(), StringComparer.Ordinal);
        for (var i = 0; i < rows.Count; i++)
        {
            var key = OwnerKeyOf(rows[i], plan);
            if (!key.HasSucceeded(out var keyValue))
                return key.PassUp<Dictionary<string, List<object>>>();

            if (!grouped.TryGetValue(keyValue!, out var list))
                return Failure.From(DefaultConfigurationProviderLog<ChildSetLoader>.SetChildOrphaned(_logger, plan.ChildName, keyValue!));

            list.Add(items[i]);
        }

        return Result<Dictionary<string, List<object>>>.Succeeded(grouped);
    }

    // The records just built are owners in their turn, under the physical key of their own row. A record with no collections of its own, or a
    // level past the last, needs none of this and its container need not declare a physical key.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> LoadGrandchildren(
        IPocoMapper childMapper,
        IChildCascadeDescriptor descriptor,
        ChildPlan plan,
        List<ConfigurationRow> rows,
        List<object> items,
        int levels,
        ChildNarrowing? narrowing,
        CancellationToken cancellationToken)
    {
        if (levels <= 0 || !childMapper.CascadeChildren.Any(d => !ConfigurationTrees.IsTree(d, descriptor.ChildType)))
            return Result.Succeeded();

        var physical = ConfigurationKeys.FieldOf(plan.Child.Keys, "Physical");
        if (physical is null)
            return Failure.From(DefaultConfigurationProviderLog<ChildSetLoader>.ContainerKeyNotDeclared(_logger, plan.ChildName, "Physical"));

        var owners = new List<ConfigurationSetOwner>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            if (rows[i].Number(physical) is not { } rowId)
                return Failure.From(DefaultConfigurationProviderLog<ChildSetLoader>.SetChildKeyUnreadable(_logger, plan.ChildName, physical));

            owners.Add(new ConfigurationSetOwner(items[i], rowId, null));
        }

        return await Load(owners, childMapper, plan.ChildName, levels, narrowing, null, cancellationToken).ConfigureAwait(false);
    }
}
