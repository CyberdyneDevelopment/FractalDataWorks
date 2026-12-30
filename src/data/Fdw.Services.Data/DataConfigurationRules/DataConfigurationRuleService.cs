using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Options;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Abstractions.DataConfigurationRules;
using Fdw.Services.Data.DataOwners;
using Fdw.Services.Data.Logging;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.DataConfigurationRules;

/// <summary>
/// The data configuration rules and their values (FDW-6345), read and written in the tables the settings name, through the configuration
/// gateway of the store that holds them. A change keeps the old version (a save that replaces the current row; a remove marks the row deleted),
/// and every write runs in one unit of work (a <see cref="ConfigurationWriteScope"/>) on that store: write, record in the administrative audit, then
/// commit, which also drops the cached reads of the tables written, so a write that cannot be recorded does not take effect. A concurrent change is last writer wins.
/// </summary>
/// <remarks>
/// Not in this service: who may change a rule (FDW-6346), that an owner, a custodian or a column exists, and the longest text a field takes.
/// The path and method are stored as one text, <c>DataConfigurationRules:Comparison:In.To</c>.
/// </remarks>
public sealed class DataConfigurationRuleService : IDataConfigurationRules
{
    private const string ItemKind = "DataConfigurationRule";
    private const string RuleDescriptionType = DataConfigurationRuleDescriptionType.OptionName;
    private const string ValueDescriptionType = DataConfigurationRuleValueDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly ILogger<DataConfigurationRuleService> _logger;
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly IEffectiveSettingsProvider _settings;
    private readonly ITenantContext _tenant;
    private readonly IAdministrativeAudit _audit;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly IPermissionHolders _holders;
    private readonly DataOwnerChecks _ownerChecks;
    private readonly IDataStoreProvider _stores;
    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionReader _reader;

    /// <summary>Initializes a new instance of the <see cref="DataConfigurationRuleService"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="gateways">Supplies the configuration gateway of the store that holds the rule tables.</param>
    /// <param name="settings">Where the rule tables are named.</param>
    /// <param name="tenant">The caller's tenant, whose own settings apply when it has them.</param>
    /// <param name="audit">Where every change is recorded.</param>
    /// <param name="authContext">Who the caller is and the permissions they hold.</param>
    /// <param name="holders">Who holds <c>datastores:write</c>, the people who may be a custodian.</param>
    /// <param name="workspaces">Answers a workspace owner by id.</param>
    /// <param name="workspaceAccess">Whether the caller may view a workspace owner.</param>
    /// <param name="stores">Answers a container with the fields it declares, for the limits.</param>
    /// <param name="writer">Writes the description of a rule and of each of its values in the unit of the write (FDW-6208).</param>
    /// <param name="reader">Reads the descriptions of the rules and values a read has just found, once for the page (FDW-6208).</param>
    /// <param name="organizations">Answers an organization owner by id.</param>
    public DataConfigurationRuleService(
        ILogger<DataConfigurationRuleService>? logger,
        IConfigurationGatewayProvider gateways,
        IEffectiveSettingsProvider settings,
        ITenantContext tenant,
        IAdministrativeAudit audit,
        IAuthenticationContextAccessor authContext,
        IPermissionHolders holders,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy workspaceAccess,
        IDataStoreProvider stores,
        IDescriptionWriter writer,
        IDescriptionReader reader,
        IOrganizationConfigurationProvider organizations)
    {
        _logger = logger ?? NullLogger<DataConfigurationRuleService>.Instance;
        _gateways = gateways;
        _settings = settings;
        _tenant = tenant;
        _audit = audit;
        _authContext = authContext;
        _holders = holders;
        _ownerChecks = new DataOwnerChecks(_logger.ForOwner<DataOwnerChecks>(), workspaces, workspaceAccess, organizations);
        _stores = stores;
        _writer = writer;
        _reader = reader;
    }

    private static readonly IReadOnlyList<string> RuleClearable = DataConfigurationRuleCatalog.Clearable(DataConfigurationRuleCatalog.RuleOwner);

    private static readonly IReadOnlyList<string> ValueClearable = DataConfigurationRuleCatalog.Clearable(DataConfigurationRuleCatalog.ValueOwner);

    private sealed record Caller(Guid UserId, IReadOnlyList<string> Permissions);

    private sealed record Opened(Tables Tables, Caller Caller, DataConfigurationRule Rule);

    private sealed record Tables(DataStoreTarget Rules, DataStoreTarget Values, IConfigurationGateway Gateway);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataConfigurationRulesPage>> List(DataConfigurationRulesQuery query, CancellationToken cancellationToken = default)
    {
        if (query.Removed is not { } removed)
            return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.RemovedMissing(_logger, query.Target.Container));

        var tables = await Resolve(cancellationToken).ConfigureAwait(false);
        if (!tables.HasSucceeded(out var tablesValue) || tablesValue is null)
            return tables.PassUp<DataConfigurationRulesPage>();

        var caller = Identify("list");
        if (!caller.HasSucceeded(out var callerValue) || callerValue is null)
            return caller.PassUp<DataConfigurationRulesPage>();

        List<IFilterNode> conditions = [.. Scope(query.Target), Equal("IsCurrent", true), Equal("IsDeleted", removed)];
        if (query.Column is not null)
            conditions.Add(Equal("Column", query.Column));
        if (query.OwnerKind is not null)
            conditions.Add(Equal("OwnerKind", query.OwnerKind));
        if (query.OwnerId is { } ownerId)
            conditions.Add(Equal("OwnerId", ownerId));

        // The rules a container holds are few, so one read of all the matching rule rows gives the total the contract carries and the page is cut from it; only the page's rules
        // are given their values, changer and custodian state.
        var rows = await Read(tablesValue, tablesValue.Rules, conditions, ["Column", "Name"], null, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
            return rows.PassUp<DataConfigurationRulesPage>();

        var page = await Rules(tablesValue, callerValue, [.. rowsValue.Skip(query.Skip).Take(query.Take)], cancellationToken).ConfigureAwait(false);
        return page.HasSucceeded(out var pageValue) && pageValue is { } items
            ? Result<DataConfigurationRulesPage>.Succeeded(new DataConfigurationRulesPage { Items = items, TotalCount = rowsValue.Count })
            : page.PassUp<DataConfigurationRulesPage>();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataConfigurationRuleLimits>> Limits(CancellationToken cancellationToken = default)
    {
        var tables = await Resolve(cancellationToken).ConfigureAwait(false);
        if (!tables.HasSucceeded(out var tablesValue) || tablesValue is null)
            return tables.PassUp<DataConfigurationRuleLimits>();

        var caller = Identify("limits");
        if (!caller.HasSucceeded(out _))
            return caller.PassUp<DataConfigurationRuleLimits>();

        var rule = await Declared(tablesValue.Rules, DataConfigurationRuleCatalog.RuleOwner, cancellationToken).ConfigureAwait(false);
        if (!rule.HasSucceeded(out var ruleValue) || ruleValue is null)
            return rule.PassUp<DataConfigurationRuleLimits>();

        var value = await Declared(tablesValue.Values, DataConfigurationRuleCatalog.ValueOwner, cancellationToken).ConfigureAwait(false);
        return value.HasSucceeded(out var valueValue) && valueValue is { } values
            ? Result<DataConfigurationRuleLimits>.Succeeded(new DataConfigurationRuleLimits { Rule = ruleValue, Value = values })
            : value.PassUp<DataConfigurationRuleLimits>();
    }

    // The maximum length each member of a rule or a value that has a column of its own declares there (the member's name with a capital first letter): a column that declares none is left out.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Dictionary<string, int>>> Declared(DataStoreTarget table, string owner, CancellationToken cancellationToken)
    {
        var container = await _stores.Get(table.DataStore, table.Path!, table.Container, cancellationToken).ConfigureAwait(false);
        if (!container.HasSucceeded(out var containerValue) || containerValue is null)
            return container.PassUp<Dictionary<string, int>>();

        var lengths = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var member in DataConfigurationRuleCatalog.Members.Where(candidate => string.Equals(candidate.Of, owner, StringComparison.Ordinal)))
        {
            var column = char.ToUpperInvariant(member.Name[0]) + member.Name[1..];
            var field = containerValue.Schema.Fields.FirstOrDefault(candidate => string.Equals(candidate.Name, column, StringComparison.OrdinalIgnoreCase));
            if (field?.Metadata is not { } metadata || !metadata.TryGetValue("MaxLength", out var declared))
                continue;

            if (declared is not (int or long) || Convert.ToInt64(declared, CultureInfo.InvariantCulture) is < 0 or > int.MaxValue)
                return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.LimitNotAWholeNumber(_logger, column, table.Container));

            lengths[member.Name] = Convert.ToInt32(declared, CultureInfo.InvariantCulture);
        }

        return Result<Dictionary<string, int>>.Succeeded(lengths);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataConfigurationRuleHistoryPage>> History(DataConfigurationRuleHistoryQuery query, CancellationToken cancellationToken = default)
    {
        var tables = await Resolve(cancellationToken).ConfigureAwait(false);
        if (!tables.HasSucceeded(out var tablesValue) || tablesValue is null)
            return tables.PassUp<DataConfigurationRuleHistoryPage>();

        var caller = Identify("history");
        if (!caller.HasSucceeded(out _))
            return caller.PassUp<DataConfigurationRuleHistoryPage>();

        var names = await RuleNames(tablesValue, query, cancellationToken).ConfigureAwait(false);
        if (!names.HasSucceeded(out var namesValue) || namesValue is null)
            return names.PassUp<DataConfigurationRuleHistoryPage>();

        if (namesValue.Count == 0)
            return Result<DataConfigurationRuleHistoryPage>.Succeeded(new DataConfigurationRuleHistoryPage { Items = [], TotalCount = 0 });

        var filter = new AdministrativeChangeFilter(query.Page, query.PageSize, null, null, null, null, null)
        {
            ItemKind = ItemKind,
            ItemIds = [.. namesValue.Keys.Select(id => id.ToString())],
        };
        var read = await _audit.Read(filter, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is null)
            return read.PassUp<DataConfigurationRuleHistoryPage>();

        var entries = HistoryEntries(readValue.Items, namesValue, tablesValue);
        return entries.HasSucceeded(out var entriesValue) && entriesValue is { } items
            ? Result<DataConfigurationRuleHistoryPage>.Succeeded(new DataConfigurationRuleHistoryPage { Items = items, TotalCount = checked((int)readValue.TotalCount) })
            : entries.PassUp<DataConfigurationRuleHistoryPage>();
    }

    // Each recorded change named through the catalog and the rule's name: a kind the catalog does not know, or a rule the container does not hold, fails the page.
    [ReturnsResultCodeRange(91680, 91681)]
    private Result<List<DataConfigurationRuleHistoryEntry>> HistoryEntries(IReadOnlyList<AdministrativeChangeRecord> changes, Dictionary<Guid, string> names, Tables tables)
    {
        var items = new List<DataConfigurationRuleHistoryEntry>();
        foreach (var change in changes)
        {
            if (DataConfigurationRuleCatalog.ChangeKind(change.ChangeKind) is not { } kind)
                return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.ChangeKindUnknown(_logger, change.ChangeKind, change.ItemId));

            if (!Guid.TryParse(change.ItemId, out var ruleId) || !names.TryGetValue(ruleId, out var ruleName))
                return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.StoredRuleUnreadable(_logger, "ItemId", tables.Rules.Container));

            items.Add(new DataConfigurationRuleHistoryEntry
            {
                At = change.OccurredAt,
                ByUserId = change.ActorUserId,
                ByName = change.ActorName,
                RuleId = ruleId,
                RuleName = ruleName,
                Kind = kind,
                OldValue = change.OldValue,
                NewValue = change.NewValue,
            });
        }

        return Result<List<DataConfigurationRuleHistoryEntry>>.Succeeded(items);
    }

    // The name of each rule the history may show, removed or not: the container's current rule rows, narrowed to the column or the one rule the query names.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Dictionary<Guid, string>>> RuleNames(Tables tables, DataConfigurationRuleHistoryQuery query, CancellationToken cancellationToken)
    {
        List<IFilterNode> conditions = [.. Scope(query.Target), Equal("IsCurrent", true)];
        if (query.Column is not null)
            conditions.Add(Equal("Column", query.Column));
        if (query.RuleId is { } ruleId)
            conditions.Add(Equal("Id", ruleId));

        var rows = await Read(tables, tables.Rules, conditions, ["Name"], null, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
            return rows.PassUp<Dictionary<Guid, string>>();

        var names = new Dictionary<Guid, string>();
        foreach (var row in rowsValue)
        {
            if (!DataConfigurationRuleRows.IdOf(row, out var id))
                return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.StoredRuleUnreadable(_logger, "Id", tables.Rules.Container));
            if (!DataConfigurationRuleRows.NameOf(row, out var name))
                return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.StoredRuleUnreadable(_logger, "Name", tables.Rules.Container));

            names[id] = name;
        }

        return Result<Dictionary<Guid, string>>.Succeeded(names);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataConfigurationRule>> Get(DataConfigurationRuleKey key, CancellationToken cancellationToken = default)
    {
        var tables = await Resolve(cancellationToken).ConfigureAwait(false);
        if (!tables.HasSucceeded(out var tablesValue) || tablesValue is null)
            return tables.PassUp<DataConfigurationRule>();

        var caller = Identify("get");
        if (!caller.HasSucceeded(out var callerValue) || callerValue is null)
            return caller.PassUp<DataConfigurationRule>();

        return await Load(tablesValue, callerValue, key, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataConfigurationRule>> Add(NewDataConfigurationRule rule, CancellationToken cancellationToken = default)
    {
        var tables = await Resolve(cancellationToken).ConfigureAwait(false);
        if (!tables.HasSucceeded(out var tablesValue) || tablesValue is null)
            return tables.PassUp<DataConfigurationRule>();

        var caller = Identify("add");
        if (!caller.HasSucceeded(out var callerValue) || callerValue is null)
            return caller.PassUp<DataConfigurationRule>();

        var named = rule.Name ?? string.Empty;
        var problems = RequiredOfNew(rule, named);
        var kind = DataConfigurationRuleChecks.Kind(_logger, named, rule.Path, rule.Method);
        IRuleKind? resolved = null;
        if (kind.HasSucceeded(out var kindValue) && kindValue is { } found)
            resolved = found;
        else
            problems.AddRange(kind.PassUp().Messages);

        problems.AddRange(DataConfigurationRuleChecks.Values(_logger, named, Joined(rule), resolved, rule.Values));
        if (rule.RequiredPermission is { } needed && !PermissionCoverage.Covers(callerValue.Permissions, needed))
            problems.Add(DataOptionRulesLog<DataConfigurationRuleService>.PermissionNotHeld(_logger, callerValue.UserId.ToString("D"), needed));

        if (problems.Count > 0)
            return Failure.From(problems);

        var custodian = await CustodianRefusals(rule.CustodianUserId!.Value, cancellationToken).ConfigureAwait(false);
        if (!custodian.IsSuccess)
            return custodian.PassUp<DataConfigurationRule>();

        var owner = await OwnerRefusals(rule.OwnerKind!, rule.OwnerId!.Value, callerValue, cancellationToken).ConfigureAwait(false);
        if (!owner.IsSuccess)
            return owner.PassUp<DataConfigurationRule>();

        var taken = await Taken(tablesValue, rule.Target, rule.Column!, rule.Name!, rule.Abbreviation!, null, cancellationToken).ConfigureAwait(false);
        if (!taken.IsSuccess)
            return taken.PassUp<DataConfigurationRule>();

        var id = Guid.CreateVersion7();
        var record = new DataConfigurationRuleRecord
        {
            Id = id,
            Name = rule.Name!,
            Abbreviation = rule.Abbreviation!,
            Description = rule.Description,
            DataStore = rule.Target.DataStore,
            DataPath = rule.Target.DataPath,
            Container = rule.Target.Container,
            Column = rule.Column!,
            Path = DataConfigurationRuleRows.Joined(rule.Path!, rule.Method!),
            OwnerKind = rule.OwnerKind!,
            OwnerId = rule.OwnerId!.Value,
            CustodianUserId = rule.CustodianUserId!.Value,
            RequiredPermission = rule.RequiredPermission,
            Active = rule.Active!.Value,
        };
        var values = rule.Values!.Select(value => ValueRecord(id, Guid.CreateVersion7(), value)).ToList();
        List<AdministrativeChangeEntry> entries = [Entry("RuleAdded", record, null, record.Name), .. values.Select(value => Entry("ValueAdded", record, null, ValueText(value)))];

        var written = await Write(
            tablesValue,
            "add",
            unit => SaveNew(unit, tablesValue, record, values, cancellationToken),
            entries,
            cancellationToken).ConfigureAwait(false);
        if (!written.IsSuccess)
            return written.PassUp<DataConfigurationRule>();

        DataOptionRulesLog<DataConfigurationRuleService>.Written(_logger, "added", record.Name, record.Container);
        return await Load(tablesValue, callerValue, new DataConfigurationRuleKey { Target = rule.Target, RuleId = id }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataConfigurationRule>> Change(DataConfigurationRuleChange change, CancellationToken cancellationToken = default)
    {
        var opened = await Open("change", change.Key, cancellationToken).ConfigureAwait(false);
        if (!opened.HasSucceeded(out var openedValue) || openedValue is null)
            return opened.PassUp<DataConfigurationRule>();

        var (tables, caller, rule) = openedValue;
        var refusals = ChangeRefusals(change, rule, caller);
        if (refusals.Count > 0)
            return Failure.From(refusals);

        if (change.CustodianUserId is { } custodian && custodian != rule.CustodianUserId)
        {
            var holder = await CustodianRefusals(custodian, cancellationToken).ConfigureAwait(false);
            if (!holder.IsSuccess)
                return holder.PassUp<DataConfigurationRule>();
        }

        var owner = await OwnerChangeRefusals(change, rule, caller, cancellationToken).ConfigureAwait(false);
        if (!owner.IsSuccess)
            return owner.PassUp<DataConfigurationRule>();

        var changed = Changed(rule, change);
        var entries = Differences(rule, changed);
        if (entries.Count == 0)
            return Result<DataConfigurationRule>.Succeeded(rule);

        if (IsRenamed(rule, changed))
        {
            var taken = await Taken(tables, rule.Target, changed.Column, changed.Name, changed.Abbreviation, rule.Id, cancellationToken).ConfigureAwait(false);
            if (!taken.IsSuccess)
                return taken.PassUp<DataConfigurationRule>();
        }

        return await Replace(tables, caller, change.Key, "changed", changed, entries, true, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataConfigurationRule>> Switch(DataConfigurationRuleKey key, bool active, CancellationToken cancellationToken = default)
    {
        var tables = await Resolve(cancellationToken).ConfigureAwait(false);
        if (!tables.HasSucceeded(out var tablesValue) || tablesValue is null)
            return tables.PassUp<DataConfigurationRule>();

        var caller = Identify("switch");
        if (!caller.HasSucceeded(out var callerValue) || callerValue is null)
            return caller.PassUp<DataConfigurationRule>();

        var current = await Load(tablesValue, callerValue, key, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue) || currentValue is null)
            return current;

        if (Forbidden(currentValue, callerValue) is { } forbidden)
            return Failure.From(forbidden);

        if (currentValue.Removed)
            return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.RuleRemoved(_logger, currentValue.Name));

        if (currentValue.Active == active)
            return current;

        var record = RecordOf(currentValue, active);
        return await Replace(tablesValue, callerValue, key, active ? "switched on" : "switched off", record,
            [Entry("ActiveChanged", record, currentValue.Active.ToString(), active.ToString())], false, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataConfigurationRule>> Remove(DataConfigurationRuleKey key, CancellationToken cancellationToken = default)
    {
        var tables = await Resolve(cancellationToken).ConfigureAwait(false);
        if (!tables.HasSucceeded(out var tablesValue) || tablesValue is null)
            return tables.PassUp<DataConfigurationRule>();

        var caller = Identify("remove");
        if (!caller.HasSucceeded(out var callerValue) || callerValue is null)
            return caller.PassUp<DataConfigurationRule>();

        var current = await Load(tablesValue, callerValue, key, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue) || currentValue is null)
            return current;

        if (Forbidden(currentValue, callerValue) is { } forbidden)
            return Failure.From(forbidden);

        if (currentValue.Removed)
            return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.RuleRemoved(_logger, currentValue.Name));

        var record = RecordOf(currentValue, currentValue.Active);
        var written = await Write(
            tablesValue,
            "removed",
            unit => Retire(unit, key.RuleId, tablesValue.Rules, cancellationToken),
            [Entry("RuleRemoved", record, record.Name, null)],
            cancellationToken).ConfigureAwait(false);
        if (!written.IsSuccess)
            return written.PassUp<DataConfigurationRule>();

        DataOptionRulesLog<DataConfigurationRuleService>.Written(_logger, "removed", record.Name, record.Container);
        return await Load(tablesValue, callerValue, key, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataConfigurationRule>> Restore(DataConfigurationRuleKey key, CancellationToken cancellationToken = default)
    {
        var tables = await Resolve(cancellationToken).ConfigureAwait(false);
        if (!tables.HasSucceeded(out var tablesValue) || tablesValue is null)
            return tables.PassUp<DataConfigurationRule>();

        var caller = Identify("restore");
        if (!caller.HasSucceeded(out var callerValue) || callerValue is null)
            return caller.PassUp<DataConfigurationRule>();

        var current = await Load(tablesValue, callerValue, key, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue) || currentValue is null)
            return current;

        if (Forbidden(currentValue, callerValue) is { } forbidden)
            return Failure.From(forbidden);

        if (!currentValue.Removed)
            return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.RuleNotRemoved(_logger, currentValue.Name));

        var taken = await Taken(tablesValue, currentValue.Target, currentValue.Column, currentValue.Name, currentValue.Abbreviation, currentValue.Id, cancellationToken).ConfigureAwait(false);
        if (!taken.IsSuccess)
            return taken.PassUp<DataConfigurationRule>();

        var record = RecordOf(currentValue, false);
        return await Replace(tablesValue, callerValue, key, "restored", record, [Entry("RuleRestored", record, null, record.Name)], false, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataConfigurationRule>> AddValues(
        DataConfigurationRuleKey key, IReadOnlyList<NewDataConfigurationRuleValue> values, CancellationToken cancellationToken = default)
    {
        var opened = await Open("add values", key, cancellationToken).ConfigureAwait(false);
        if (!opened.HasSucceeded(out var openedValue) || openedValue is null)
            return opened.PassUp<DataConfigurationRule>();

        var (tables, caller, rule) = openedValue;
        var problems = AddedProblems(rule, values);
        if (problems.Count > 0)
            return Failure.From(problems);

        var record = RecordOf(rule, rule.Active);
        var added = values.Select(value => ValueRecord(rule.Id, Guid.CreateVersion7(), value)).ToList();
        var written = await Write(
            tables,
            "values added",
            unit => SaveValues(unit, tables, record, added, cancellationToken),
            [.. added.Select(value => Entry("ValueAdded", record, null, ValueText(value)))],
            cancellationToken).ConfigureAwait(false);
        if (!written.IsSuccess)
            return written.PassUp<DataConfigurationRule>();

        DataOptionRulesLog<DataConfigurationRuleService>.Written(_logger, "values added", record.Name, record.Container);
        return await Load(tables, caller, key, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataConfigurationRule>> ChangeValue(DataConfigurationRuleValueChange change, CancellationToken cancellationToken = default)
    {
        var opened = await Open("change value", change.Key, cancellationToken).ConfigureAwait(false);
        if (!opened.HasSucceeded(out var openedValue) || openedValue is null)
            return opened.PassUp<DataConfigurationRule>();

        var (tables, caller, rule) = openedValue;
        var existing = rule.Values.FirstOrDefault(value => value.Id == change.ValueId);
        if (existing is null)
            return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.ValueNotFound(_logger, change.ValueId.ToString(), rule.Name));

        if (NotClearable(change.Clear, ValueClearable) is { } notClearable)
            return Failure.From(notClearable);

        var merged = Merged(existing, change);
        var problems = DataConfigurationRuleChecks.One(_logger, rule.Name, merged.Ordinal ?? existing.Ordinal, merged);
        if (problems.Count > 0)
            return Failure.From(problems);

        var record = RecordOf(rule, rule.Active);
        var replaced = ValueRecord(rule.Id, existing.Id, merged);
        var written = await Write(
            tables,
            "value changed",
            async unit =>
            {
                var saved = await Save(unit, replaced, true, tables.Values, cancellationToken).ConfigureAwait(false);
                return saved.IsSuccess
                    ? await DescribeValue(unit, record, replaced, cancellationToken).ConfigureAwait(false)
                    : saved;
            },
            [Entry("ValueChanged", record, ValueText(existing), ValueText(replaced))],
            cancellationToken).ConfigureAwait(false);
        if (!written.IsSuccess)
            return written.PassUp<DataConfigurationRule>();

        DataOptionRulesLog<DataConfigurationRuleService>.Written(_logger, "value changed", record.Name, record.Container);
        return await Load(tables, caller, change.Key, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataConfigurationRule>> RemoveValues(
        DataConfigurationRuleKey key, IReadOnlyList<Guid> valueIds, CancellationToken cancellationToken = default)
    {
        var tables = await Resolve(cancellationToken).ConfigureAwait(false);
        if (!tables.HasSucceeded(out var tablesValue) || tablesValue is null)
            return tables.PassUp<DataConfigurationRule>();

        var caller = Identify("remove values");
        if (!caller.HasSucceeded(out var callerValue) || callerValue is null)
            return caller.PassUp<DataConfigurationRule>();

        var current = await Load(tablesValue, callerValue, key, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue) || currentValue is null)
            return current;

        if (Forbidden(currentValue, callerValue) is { } forbidden)
            return Failure.From(forbidden);

        var rule = currentValue;
        if (rule.Removed)
            return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.RuleRemoved(_logger, rule.Name));

        var removing = new List<DataConfigurationRuleValue>();
        foreach (var id in valueIds)
        {
            var found = rule.Values.FirstOrDefault(value => value.Id == id);
            if (found is null)
                return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.ValueNotFound(_logger, id.ToString(), rule.Name));

            removing.Add(found);
        }

        var remaining = rule.Values.Count - removing.Count;
        var kind = DataConfigurationRuleChecks.Kind(_logger, rule.Name, rule.Path, rule.Method);
        if (!kind.HasSucceeded(out var kindValue) || kindValue is not { } resolved)
            return kind.PassUp<DataConfigurationRule>();

        if (remaining < resolved.MinValues)
            return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.ValueCountNotTaken(
                _logger, rule.Name, DataConfigurationRuleRows.Joined(rule.Path, rule.Method), DataConfigurationRuleChecks.Takes(resolved), remaining));

        var record = RecordOf(rule, rule.Active);
        var written = await Write(
            tablesValue,
            "values removed",
            async unit =>
            {
                foreach (var value in removing)
                {
                    var retired = await Retire(unit, value.Id, tablesValue.Values, cancellationToken).ConfigureAwait(false);
                    if (!retired.IsSuccess)
                        return retired;
                }

                return Result.Succeeded();
            },
            [.. removing.Select(value => Entry("ValueRemoved", record, ValueText(value), null))],
            cancellationToken).ConfigureAwait(false);
        if (!written.IsSuccess)
            return written.PassUp<DataConfigurationRule>();

        DataOptionRulesLog<DataConfigurationRuleService>.Written(_logger, "values removed", record.Name, record.Container);
        return await Load(tablesValue, callerValue, key, cancellationToken).ConfigureAwait(false);
    }

    // The person asking: a signed-in user with the permissions the token carries. Reading a rule needs it too, because every rule states whether this caller may change it.
    [ReturnsResultCodes(51683)]
    private Result<Caller> Identify(string operation)
    {
        if (_authContext.Current is not { IsAuthenticated: true } context || !Guid.TryParse(context.UserId, out var userId))
            return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.CallerNotIdentified(_logger, operation));

        return Result<Caller>.Succeeded(new Caller(userId, [.. context.Permissions]));
    }

    // The custodian controls who may change a rule: the custodian, or a holder of the permission the rule names.
    private static bool MayChange(Caller caller, Guid custodian, string? requiredPermission) =>
        caller.UserId == custodian || (requiredPermission is { } permission && PermissionCoverage.Covers(caller.Permissions, permission));

    [ReturnsResultCodes(101680)]
    private IGenericMessage? Forbidden(DataConfigurationRule rule, Caller caller) =>
        rule.CanChange ? null : DataOptionRulesLog<DataConfigurationRuleService>.RuleChangeForbidden(_logger, caller.UserId.ToString("D"), rule.Name, rule.RequiredPermission ?? string.Empty);

    // What every write that changes a rule starts with: the tables, who is asking, the rule as stored, that the caller may change it, and that it is not removed.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Opened>> Open(string operation, DataConfigurationRuleKey key, CancellationToken cancellationToken)
    {
        var tables = await Resolve(cancellationToken).ConfigureAwait(false);
        if (!tables.HasSucceeded(out var tablesValue) || tablesValue is null)
            return tables.PassUp<Opened>();

        var caller = Identify(operation);
        if (!caller.HasSucceeded(out var callerValue) || callerValue is null)
            return caller.PassUp<Opened>();

        var loaded = await Load(tablesValue, callerValue, key, cancellationToken).ConfigureAwait(false);
        if (!loaded.HasSucceeded(out var loadedValue) || loadedValue is null)
            return loaded.PassUp<Opened>();

        if (Forbidden(loadedValue, callerValue) is { } forbidden)
            return Failure.From(forbidden);

        return loadedValue.Removed
            ? Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.RuleRemoved(_logger, loadedValue.Name))
            : Result<Opened>.Succeeded(new Opened(tablesValue, callerValue, loadedValue));
    }

    // A custodian is a holder of datastores:write (FDW-7071: the answer is a result). A success when the person is one; the CustodianNotFound refusal when the person is not;
    // the holders read passed up whole when it did not succeed, so a cancel stays a cancel and an outage keeps its own code.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> CustodianRefusals(Guid custodian, CancellationToken cancellationToken)
    {
        var holders = await DataOptionCustodianHolders.Get(_holders, _tenant, cancellationToken).ConfigureAwait(false);
        if (!holders.HasSucceeded(out var holdersValue) || holdersValue is null)
            return holders.PassUp<IReadOnlyList<Guid>>().WithoutValue();

        return holdersValue.Contains(custodian)
            ? Result.Succeeded()
            : Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.CustodianNotFound(_logger, custodian.ToString("D")));
    }

    // A change that names the owner the rule already has is not checked again; one that names a different owner is checked as an add is.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> OwnerChangeRefusals(DataConfigurationRuleChange change, DataConfigurationRule rule, Caller caller, CancellationToken cancellationToken)
    {
        var ownerKind = change.OwnerKind ?? rule.OwnerKind;
        var ownerId = change.OwnerId ?? rule.OwnerId;
        if (string.Equals(ownerKind, rule.OwnerKind, StringComparison.Ordinal) && ownerId == rule.OwnerId)
            return Result.Succeeded();

        return await OwnerRefusals(ownerKind, ownerId, caller, cancellationToken).ConfigureAwait(false);
    }

    // The owner's checks are the shared ones (FDW-8785): the data set owner is judged by the same piece, so the two cannot drift. A success when the owner
    // passes; the refusal, or a cancel passed up whole, otherwise (FDW-7071).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result> OwnerRefusals(string ownerKind, Guid ownerId, Caller caller, CancellationToken cancellationToken)
        => _ownerChecks.Refusals(ownerKind, ownerId, caller.UserId, _tenant.TenantId, cancellationToken);

    // Why a change is refused before anything is written: a field that cannot be cleared, a path or method the option layer does not know or whose value count the rule's values do not fit, an owner kind that is not one, and a permission the caller does not hold.
    private List<IGenericMessage> ChangeRefusals(DataConfigurationRuleChange change, DataConfigurationRule rule, Caller caller)
    {
        var problems = new List<IGenericMessage>();
        if (NotClearable(change.Clear, RuleClearable) is { } notClearable)
            problems.Add(notClearable);

        problems.AddRange(PathProblems(change, rule));
        if (change.OwnerKind is not null && DataConfigurationRuleChecks.Owner(_logger, change.OwnerKind) is { } ownerProblem)
            problems.Add(ownerProblem);

        if (change.RequiredPermission is { } requested && !PermissionCoverage.Covers(caller.Permissions, requested))
            problems.Add(DataOptionRulesLog<DataConfigurationRuleService>.PermissionNotHeld(_logger, caller.UserId.ToString("D"), requested));

        return problems;
    }

    // The first field a clear list names that the record cannot clear.
    [ReturnsResultCodes(21704)]
    private IGenericMessage? NotClearable(IReadOnlyList<string>? clear, IReadOnlyList<string> allowed)
    {
        foreach (var field in clear ?? [])
        {
            if (!allowed.Contains(field, StringComparer.Ordinal))
                return DataOptionRulesLog<DataConfigurationRuleService>.FieldNotClearable(_logger, field);
        }

        return null;
    }

    private List<IGenericMessage> PathProblems(DataConfigurationRuleChange change, DataConfigurationRule rule)
    {
        var problems = new List<IGenericMessage>();
        if (change.Path is null && change.Method is null)
            return problems;

        var path = change.Path ?? rule.Path;
        var method = change.Method ?? rule.Method;
        var kind = DataConfigurationRuleChecks.Kind(_logger, rule.Name, path, method);
        if (!kind.HasSucceeded(out var kindValue) || kindValue is not { } resolved)
            problems.AddRange(kind.PassUp().Messages);
        else if (CountProblem(rule.Name, path, method, resolved, rule.Values.Count) is { } count)
            problems.Add(count);

        return problems;
    }

    // The values a rule is given are checked on their own and then against what the rule's kind takes in all.
    private List<IGenericMessage> AddedProblems(DataConfigurationRule rule, IReadOnlyList<NewDataConfigurationRuleValue> values)
    {
        var problems = new List<IGenericMessage>();
        for (var index = 0; index < values.Count; index++)
            problems.AddRange(DataConfigurationRuleChecks.One(_logger, rule.Name, index + 1, values[index]));

        var kind = DataConfigurationRuleChecks.Kind(_logger, rule.Name, rule.Path, rule.Method);
        if (!kind.HasSucceeded(out var kindValue) || kindValue is not { } resolved)
            problems.AddRange(kind.PassUp().Messages);
        else if (CountProblem(rule.Name, rule.Path, rule.Method, resolved, rule.Values.Count + values.Count) is { } count)
            problems.Add(count);

        return problems;
    }

    [ReturnsResultCodes(21689)]
    private IGenericMessage? CountProblem(string rule, IReadOnlyList<string> path, string method, IRuleKind kind, int count) =>
        count < kind.MinValues || (kind.MaxValues is { } most && count > most)
            ? DataOptionRulesLog<DataConfigurationRuleService>.ValueCountNotTaken(_logger, rule, DataConfigurationRuleRows.Joined(path, method), DataConfigurationRuleChecks.Takes(kind), count)
            : null;

    private static bool IsRenamed(DataConfigurationRule rule, DataConfigurationRuleRecord changed) =>
        !string.Equals(changed.Name, rule.Name, StringComparison.Ordinal)
        || !string.Equals(changed.Abbreviation, rule.Abbreviation, StringComparison.Ordinal)
        || !string.Equals(changed.Column, rule.Column, StringComparison.Ordinal);

    // The rule as it will be stored: what the change states over what is stored, three groups of fields each in its own method.
    private static DataConfigurationRuleRecord Changed(DataConfigurationRule rule, DataConfigurationRuleChange change)
    {
        var record = RecordOf(rule, rule.Active);
        var clear = change.Clear ?? [];
        Labelled(record, rule, change, clear);
        Placed(record, rule, change);
        Governed(record, rule, change, clear);
        return record;
    }

    private static void Labelled(DataConfigurationRuleRecord record, DataConfigurationRule rule, DataConfigurationRuleChange change, IReadOnlyList<string> clear)
    {
        record.Name = change.Name ?? rule.Name;
        record.Abbreviation = change.Abbreviation ?? rule.Abbreviation;
        record.Description = clear.Contains("description", StringComparer.Ordinal) ? null : change.Description ?? rule.Description;
    }

    private static void Placed(DataConfigurationRuleRecord record, DataConfigurationRule rule, DataConfigurationRuleChange change)
    {
        record.Column = change.Column ?? rule.Column;
        record.Path = DataConfigurationRuleRows.Joined(change.Path ?? rule.Path, change.Method ?? rule.Method);
    }

    private static void Governed(DataConfigurationRuleRecord record, DataConfigurationRule rule, DataConfigurationRuleChange change, IReadOnlyList<string> clear)
    {
        record.OwnerKind = change.OwnerKind ?? rule.OwnerKind;
        record.OwnerId = change.OwnerId ?? rule.OwnerId;
        record.CustodianUserId = change.CustodianUserId ?? rule.CustodianUserId;
        record.RequiredPermission = clear.Contains("requiredPermission", StringComparer.Ordinal) ? null : change.RequiredPermission ?? rule.RequiredPermission;
    }

    // A value as it will be stored: what the change states over what is stored, its content and its labels each in their own method.
    private static NewDataConfigurationRuleValue Merged(DataConfigurationRuleValue existing, DataConfigurationRuleValueChange change)
    {
        var content = Content(existing, change);
        var labels = Labels(existing, change);
        return new NewDataConfigurationRuleValue
        {
            Kind = content.Kind,
            Value = content.Value,
            Parameter = content.Parameter,
            Name = labels.Name,
            Abbreviation = labels.Abbreviation,
            Description = labels.Description,
            Ordinal = change.Ordinal ?? existing.Ordinal,
        };
    }

    // Changing the kind to say a parameter, or to say a literal, drops the other member.
    private static (string Kind, string? Value, string? Parameter) Content(DataConfigurationRuleValue existing, DataConfigurationRuleValueChange change) =>
        (change.Kind ?? existing.Kind,
         change.Kind is not null && change.Value is null && change.Parameter is not null ? null : change.Value ?? existing.Value,
         change.Kind is not null && change.Parameter is null && change.Value is not null ? null : change.Parameter ?? existing.Parameter);

    private static (string? Name, string? Abbreviation, string? Description) Labels(DataConfigurationRuleValue existing, DataConfigurationRuleValueChange change)
    {
        var clear = change.Clear ?? [];
        return (
            clear.Contains("name", StringComparer.Ordinal) ? null : change.Name ?? existing.Name,
            clear.Contains("abbreviation", StringComparer.Ordinal) ? null : change.Abbreviation ?? existing.Abbreviation,
            clear.Contains("description", StringComparer.Ordinal) ? null : change.Description ?? existing.Description);
    }

    // The tables the four rule settings name (never the option row service's), and the configuration gateway of their store; the first setting not set is the refusal, never a default.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Tables>> Resolve(CancellationToken cancellationToken)
    {
        string[] names =
        [
            SettingDefinitions.DataConfigurationRuleDataStore,
            SettingDefinitions.DataConfigurationRulePath,
            SettingDefinitions.DataConfigurationRuleContainer,
            SettingDefinitions.DataConfigurationRuleValueContainer,
        ];
        var named = new List<string>();
        foreach (var name in names)
        {
            var read = await _settings.Read<string>(name, _tenant.TenantId, null, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue) || readValue is not { } found)
                return read.PassUp<Tables>();

            if (!found.TryGetValue(out var value) || string.IsNullOrWhiteSpace(value))
                return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.RuleSettingNotSet(_logger, name));

            named.Add(value);
        }

        var gateway = _gateways.Get(named[0]);
        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is null)
            return gateway.PassUp<Tables>();

        return Result<Tables>.Succeeded(new Tables(
            new DataStoreTarget(named[0], named[1], named[2]), new DataStoreTarget(named[0], named[1], named[3]), gatewayValue));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<Dictionary<string, object?>>>> Read(
        Tables tables, DataStoreTarget table, IReadOnlyList<IFilterNode> conditions, IReadOnlyList<string> order, PagingExpression? paging, CancellationToken cancellationToken)
    {
        var command = new QueryCommand<Dictionary<string, object?>>
        {
            Filter = And(conditions),
            Ordering = new OrderingExpression { OrderedFields = [.. order.Select(field => new OrderedField { PropertyName = field, Direction = SortDirections.Ascending })] },
            Paging = paging,
        };

        var rows = await tables.Gateway.Execute<IEnumerable<Dictionary<string, object?>>>(command, table, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
        {
            DataOptionRulesLog<DataConfigurationRuleService>.RuleTablesUnreadable(_logger, table.Container, table.DataStore);
            return rows.PassUp<List<Dictionary<string, object?>>>();
        }

        return Result<List<Dictionary<string, object?>>>.Succeeded([.. rowsValue]);
    }

    // One rule of a container with its values, removed or not.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DataConfigurationRule>> Load(Tables tables, Caller caller, DataConfigurationRuleKey key, CancellationToken cancellationToken)
    {
        List<IFilterNode> conditions = [.. Scope(key.Target), Equal("IsCurrent", true), Equal("Id", key.RuleId)];
        var rows = await Read(tables, tables.Rules, conditions, ["Name"], null, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
            return rows.PassUp<DataConfigurationRule>();

        if (rowsValue.Count == 0)
            return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.RuleNotFound(_logger, key.RuleId.ToString(), key.Target.Container));

        var rules = await Rules(tables, caller, rowsValue, cancellationToken).ConfigureAwait(false);
        return rules.HasSucceeded(out var rulesValue) && rulesValue is { Count: > 0 } found
            ? Result<DataConfigurationRule>.Succeeded(found[0])
            : rules.PassUp<DataConfigurationRule>();
    }

    // The rules the rows describe, each with its current values (one query for all of them), who last changed it (one read of the audit) and whether its custodian still
    // holds datastores:write (one read of the holders; a read that fails fails the page with its own message, never a guessed state).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<DataConfigurationRule>>> Rules(Tables tables, Caller caller, List<Dictionary<string, object?>> rows, CancellationToken cancellationToken)
    {
        var ids = RuleIds(tables, rows);
        if (!ids.HasSucceeded(out var idsValue) || idsValue is null)
            return ids.PassUp<IReadOnlyList<DataConfigurationRule>>();

        var byRule = await ValuesByRule(tables, idsValue, cancellationToken).ConfigureAwait(false);
        if (!byRule.HasSucceeded(out var byRuleValue) || byRuleValue is null)
            return byRule.PassUp<IReadOnlyList<DataConfigurationRule>>();

        // The rules' descriptions are not columns: one read of the descriptions table, in the language of the caller's tenant, for the whole page (FDW-6208).
        var texts = await _reader.ReadMany(RuleDescriptionType, DescriptionSubType, idsValue, cancellationToken).ConfigureAwait(false);
        if (!texts.HasSucceeded(out var textsValue) || textsValue is null)
            return texts.PassUp<IReadOnlyList<DataConfigurationRule>>();

        var changers = await Changers(idsValue, cancellationToken).ConfigureAwait(false);
        if (!changers.HasSucceeded(out var changersValue) || changersValue is null)
            return changers.PassUp<IReadOnlyList<DataConfigurationRule>>();

        var holders = await DataOptionCustodianHolders.Get(_holders, _tenant, cancellationToken).ConfigureAwait(false);
        if (!holders.HasSucceeded(out var holdersValue) || holdersValue is null)
            return holders.PassUp<IReadOnlyList<DataConfigurationRule>>();

        return Compose(tables, caller, rows, idsValue, byRuleValue, textsValue, changersValue, holdersValue);
    }

    // The page's rules, each made from its row, its values, its description, who last changed it and whether its custodian still holds the permission (FDW-6208 moved the fill of
    // the description into this read, which took Rules over the branch limit, so the making of each rule is a member of its own).
    [ReturnsResultCodes(91010, 91680)]
    private Result<IReadOnlyList<DataConfigurationRule>> Compose(
        Tables tables, Caller caller, List<Dictionary<string, object?>> rows, List<Guid> ids, Dictionary<Guid, List<DataConfigurationRuleValue>> byRule,
        IReadOnlyDictionary<Guid, DescriptionEntry> texts, Dictionary<Guid, Guid> changers, IReadOnlyList<Guid> holders)
    {
        var rules = new List<DataConfigurationRule>();
        for (var index = 0; index < rows.Count; index++)
        {
            var id = ids[index];
            var rule = DataConfigurationRuleRows.ToRule(
                rows[index], byRule.GetValueOrDefault(id) ?? [], tables.Rules.Container, _logger,
                (custodian, permission) => MayChange(caller, custodian, permission), ruleId => changers.TryGetValue(ruleId, out var changer) ? changer : null,
                custodian => holders.Contains(custodian) ? DataOptionCustodianStates.Holder.Name : DataOptionCustodianStates.NoLongerHolder.Name,
                texts.TryGetValue(id, out var described) ? described.Text : null);
            if (!rule.HasSucceeded(out var ruleValue) || ruleValue is null)
                return rule.PassUp<IReadOnlyList<DataConfigurationRule>>();

            rules.Add(ruleValue);
        }

        return Result<IReadOnlyList<DataConfigurationRule>>.Succeeded(rules);
    }

    // The id of each stored rule row, in the order of the rows.
    [ReturnsResultCodes(91680)]
    private Result<List<Guid>> RuleIds(Tables tables, List<Dictionary<string, object?>> rows)
    {
        var ids = new List<Guid>();
        foreach (var row in rows)
        {
            if (!DataConfigurationRuleRows.IdOf(row, out var id))
                return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.StoredRuleUnreadable(_logger, "Id", tables.Rules.Container));

            ids.Add(id);
        }

        return Result<List<Guid>>.Succeeded(ids);
    }

    // The current values of the rules, read in one query and grouped by the rule they belong to.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Dictionary<Guid, List<DataConfigurationRuleValue>>>> ValuesByRule(Tables tables, List<Guid> ids, CancellationToken cancellationToken)
    {
        var byRule = new Dictionary<Guid, List<DataConfigurationRuleValue>>();
        if (ids.Count == 0)
            return Result<Dictionary<Guid, List<DataConfigurationRuleValue>>>.Succeeded(byRule);

        List<IFilterNode> conditions = [Equal("IsCurrent", true), Equal("IsDeleted", false), In("DataConfigurationRuleId", ids)];
        var valueRows = await Read(tables, tables.Values, conditions, ["Ordinal"], null, cancellationToken).ConfigureAwait(false);
        if (!valueRows.HasSucceeded(out var valueRowsValue) || valueRowsValue is null)
            return valueRows.PassUp<Dictionary<Guid, List<DataConfigurationRuleValue>>>();

        // The values' descriptions are not columns either: one read of the descriptions the rules own, for every rule of the page (FDW-6208).
        var texts = await _reader.ReadOwnedBy(ValueDescriptionType, DescriptionSubType, ids, cancellationToken).ConfigureAwait(false);
        if (!texts.HasSucceeded(out var textsValue) || textsValue is null)
            return texts.PassUp<Dictionary<Guid, List<DataConfigurationRuleValue>>>();

        foreach (var row in valueRowsValue)
        {
            if (!DataConfigurationRuleRows.RuleIdOf(row, out var owner))
                return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.StoredRuleUnreadable(_logger, "DataConfigurationRuleId", tables.Values.Container));

            var value = DataConfigurationRuleRows.ToValue(row, tables.Values.Container, _logger, textsValue);
            if (!value.HasSucceeded(out var valueValue) || valueValue is null)
                return value.PassUp<Dictionary<Guid, List<DataConfigurationRuleValue>>>();

            if (!byRule.TryGetValue(owner, out var list))
                byRule[owner] = list = [];

            list.Add(valueValue);
        }

        return Result<Dictionary<Guid, List<DataConfigurationRuleValue>>>.Succeeded(byRule);
    }

    // Who last changed each rule: the actor of its newest recorded change, in one read of the audit for the whole page. A rule with no recorded change has none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Dictionary<Guid, Guid>>> Changers(List<Guid> ruleIds, CancellationToken cancellationToken)
    {
        var changers = new Dictionary<Guid, Guid>();
        if (ruleIds.Count == 0)
            return Result<Dictionary<Guid, Guid>>.Succeeded(changers);

        var filter = new AdministrativeChangeFilter(1, ruleIds.Count, null, null, null, null, null)
        {
            ItemKind = ItemKind,
            ItemIds = [.. ruleIds.Select(id => id.ToString())],
            NewestOfEachItem = true,
        };
        var read = await _audit.Read(filter, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is null)
            return read.PassUp<Dictionary<Guid, Guid>>();

        foreach (var change in readValue.Items)
        {
            if (Guid.TryParse(change.ItemId, out var id))
                changers[id] = change.ActorUserId;
        }

        return Result<Dictionary<Guid, Guid>>.Succeeded(changers);
    }

    // A name or an abbreviation another current, not removed rule of the column already has (FDW-7071: the answer is a result). A success when neither is taken; the
    // RuleNameTaken or RuleAbbreviationTaken refusal when one is; the read passed up whole when it did not succeed (it has logged the unreadable table).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Taken(Tables tables, DataConfigurationRuleContainer target, string column, string name, string abbreviation, Guid? except, CancellationToken cancellationToken)
    {
        foreach (var (field, value) in new[] { ("Name", name), ("Abbreviation", abbreviation) })
        {
            List<IFilterNode> conditions = [.. Scope(target), Equal("IsCurrent", true), Equal("IsDeleted", false), Equal("Column", column), Equal(field, value)];
            var rows = await Read(tables, tables.Rules, conditions, ["Name"], null, cancellationToken).ConfigureAwait(false);
            if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
                return rows.PassUp<List<Dictionary<string, object?>>>().WithoutValue();

            if (rowsValue.Any(row => except is not { } own || !row.TryGetValue("Id", out var id) || !string.Equals(id?.ToString(), own.ToString(), StringComparison.OrdinalIgnoreCase)))
                return Failure.From(string.Equals(field, "Name", StringComparison.Ordinal) ? DataOptionRulesLog<DataConfigurationRuleService>.RuleNameTaken(_logger, value, column) : DataOptionRulesLog<DataConfigurationRuleService>.RuleAbbreviationTaken(_logger, value, column));
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DataConfigurationRule>> Replace(
        Tables tables, Caller caller, DataConfigurationRuleKey key, string operation, DataConfigurationRuleRecord record, IReadOnlyList<AdministrativeChangeEntry> entries, bool describes,
        CancellationToken cancellationToken)
    {
        // A change of the rule keeps its description in step in the same unit; a switch or a restore changes no text, so it writes none (FDW-6208).
        var written = await Write(
            tables,
            operation,
            async unit =>
            {
                var saved = await Save(unit, record, true, tables.Rules, cancellationToken).ConfigureAwait(false);
                return saved.IsSuccess && describes
                    ? await DescribeRule(unit, record, cancellationToken).ConfigureAwait(false)
                    : saved;
            },
            entries,
            cancellationToken).ConfigureAwait(false);
        if (!written.IsSuccess)
            return written.PassUp<DataConfigurationRule>();

        DataOptionRulesLog<DataConfigurationRuleService>.Written(_logger, operation, record.Name, record.Container);
        return await Load(tables, caller, key, cancellationToken).ConfigureAwait(false);
    }

    // A new rule's rows, then its descriptions, in the one unit: the rule, its description, and for each value its row and its description (FDW-6208).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> SaveNew(
        ConfigurationWriteScope unit, Tables tables, DataConfigurationRuleRecord rule, IReadOnlyList<DataConfigurationRuleValueRecord> values, CancellationToken cancellationToken)
    {
        var saved = await Save(unit, rule, false, tables.Rules, cancellationToken).ConfigureAwait(false);
        if (!saved.IsSuccess)
            return saved;

        saved = await DescribeRule(unit, rule, cancellationToken).ConfigureAwait(false);
        return saved.IsSuccess
            ? await SaveValues(unit, tables, rule, values, cancellationToken).ConfigureAwait(false)
            : saved;
    }

    // New values of a rule: each row, then its description, in the unit (FDW-6208).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> SaveValues(
        ConfigurationWriteScope unit, Tables tables, DataConfigurationRuleRecord rule, IReadOnlyList<DataConfigurationRuleValueRecord> values, CancellationToken cancellationToken)
    {
        foreach (var value in values)
        {
            var saved = await Save(unit, value, false, tables.Values, cancellationToken).ConfigureAwait(false);
            if (!saved.IsSuccess)
                return saved;

            saved = await DescribeValue(unit, rule, value, cancellationToken).ConfigureAwait(false);
            if (!saved.IsSuccess)
                return saved;
        }

        return Result.Succeeded();
    }

    // The description of the rule, kept in step in the unit of the write that saved the rule (FDW-6208): the text the write carries is saved in the language of today, and a write
    // that carries none removes the description the rule had, so none is invented and none is left behind.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result> DescribeRule(ConfigurationWriteScope unit, DataConfigurationRuleRecord record, CancellationToken cancellationToken)
        => _writer.Describe(RuleDescriptionType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);

    // The description of one value of the rule, owned by the rule and named by the value it holds (a literal or a parameter, as the audit names it); the same rule as the rule's.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> DescribeValue(ConfigurationWriteScope unit, DataConfigurationRuleRecord rule, DataConfigurationRuleValueRecord value, CancellationToken cancellationToken)
    {
        var language = await _writer.Language(cancellationToken).ConfigureAwait(false);
        if (!language.HasSucceeded(out var languageValue) || languageValue is not { } tag)
            return language.PassUp();

        var key = new DescriptionKey(ValueDescriptionType, DescriptionSubType, value.Id, tag);
        return string.IsNullOrWhiteSpace(value.Description)
            ? await _writer.Delete(key, unit, cancellationToken).ConfigureAwait(false)
            : await _writer.Save(key, ValueText(value) ?? string.Empty, new DescriptionOwner(rule.Id, rule.Name), value.Description, unit, cancellationToken).ConfigureAwait(false);
    }

    // The order of every write: write, record, commit. The unit is a ConfigurationWriteScope opened on the store the rule tables are on, so its commit also drops the gateway's
    // cached reads of every table the unit wrote (FDW-7248): the read that follows a write is never the one kept from before it. A failure before the commit rolls everything back,
    // so a change that cannot be recorded does not take effect.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsCodesOfArgument(nameof(writes))]
    private async Task<Result> Write(
        Tables tables, string operation, Func<ConfigurationWriteScope, Task<Result>> writes, IReadOnlyList<AdministrativeChangeEntry> entries, CancellationToken cancellationToken)
    {
        var begun = await ConfigurationWriteScope.Begin(tables.Gateway, tables.Rules.DataStore, _logger, cancellationToken).ConfigureAwait(false);
        if (!begun.HasSucceeded(out var begunValue))
            return begun.Caused(DataOptionRulesLog<DataConfigurationRuleService>.OptionsStoreNotTransactional(_logger, tables.Rules.DataStore)).WithoutValue();

        if (begunValue is null)
            return Failure.From(DataOptionRulesLog<DataConfigurationRuleService>.OptionsStoreNotTransactional(_logger, tables.Rules.DataStore));

        var unit = begunValue;
        await using (unit.ConfigureAwait(false))
        {
            var written = await writes(unit).ConfigureAwait(false);
            if (!written.IsSuccess)
            {
                await unit.Rollback(cancellationToken).ConfigureAwait(false);
                return written.Caused(DataOptionRulesLog<DataConfigurationRuleService>.RuleTablesRefusedWrite(_logger, operation, tables.Rules.Container, tables.Rules.DataStore));
            }

            var recorded = await _audit.RecordAll(entries, cancellationToken).ConfigureAwait(false);
            if (!recorded.IsSuccess)
            {
                await unit.Rollback(cancellationToken).ConfigureAwait(false);
                return recorded;
            }

            var committed = await unit.Commit(cancellationToken).ConfigureAwait(false);
            return committed.IsSuccess
                ? committed
                : committed.Caused(DataOptionRulesLog<DataConfigurationRuleService>.RuleTablesRefusedWrite(_logger, operation + " (commit)", tables.Rules.Container, tables.Rules.DataStore));
        }
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> Save<T>(ConfigurationWriteScope unit, T record, bool replacesCurrent, DataStoreTarget table, CancellationToken cancellationToken)
        where T : class
    {
        var saved = await unit.Write(new ConfigurationSaveCommand<T>(record, replacesCurrent), table, cancellationToken).ConfigureAwait(false);
        return saved.WithoutValue();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> Retire(ConfigurationWriteScope unit, Guid id, DataStoreTarget table, CancellationToken cancellationToken)
    {
        var retired = await unit.Write(
            new ConfigurationRetireCommand(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Id"] = id }, markDeleted: true), table, cancellationToken).ConfigureAwait(false);
        return retired.WithoutValue();
    }

    private List<IGenericMessage> RequiredOfNew(NewDataConfigurationRule rule, string named)
    {
        var problems = new List<IGenericMessage>();
        if (string.IsNullOrWhiteSpace(rule.Name))
            problems.Add(DataOptionRulesLog<DataConfigurationRuleService>.RuleNameMissing(_logger, rule.Target.Container, rule.Column ?? string.Empty));
        if (string.IsNullOrWhiteSpace(rule.Abbreviation))
            problems.Add(DataOptionRulesLog<DataConfigurationRuleService>.RuleAbbreviationMissing(_logger, named));
        if (string.IsNullOrWhiteSpace(rule.Column))
            problems.Add(DataOptionRulesLog<DataConfigurationRuleService>.RuleColumnMissing(_logger, named, rule.Target.Container));
        if (string.IsNullOrWhiteSpace(rule.OwnerKind) || rule.OwnerId is null)
            problems.Add(DataOptionRulesLog<DataConfigurationRuleService>.OwnerMissing(_logger, named));
        else if (DataConfigurationRuleChecks.Owner(_logger, rule.OwnerKind) is { } ownerProblem)
            problems.Add(ownerProblem);
        if (rule.CustodianUserId is null)
            problems.Add(DataOptionRulesLog<DataConfigurationRuleService>.CustodianMissing(_logger, named));
        if (rule.Active is null)
            problems.Add(DataOptionRulesLog<DataConfigurationRuleService>.ActiveMissing(_logger, named));
        return problems;
    }

    private static string Joined(NewDataConfigurationRule rule) =>
        rule.Path is null ? string.Empty : DataConfigurationRuleRows.Joined(rule.Path, rule.Method ?? string.Empty);

    private static DataConfigurationRuleRecord RecordOf(DataConfigurationRule rule, bool active) => new()
    {
        Id = rule.Id,
        Name = rule.Name,
        Abbreviation = rule.Abbreviation,
        Description = rule.Description,
        DataStore = rule.Target.DataStore,
        DataPath = rule.Target.DataPath,
        Container = rule.Target.Container,
        Column = rule.Column,
        Path = DataConfigurationRuleRows.Joined(rule.Path, rule.Method),
        OwnerKind = rule.OwnerKind,
        OwnerId = rule.OwnerId,
        CustodianUserId = rule.CustodianUserId,
        RequiredPermission = rule.RequiredPermission,
        Active = active,
    };

    private static DataConfigurationRuleValueRecord ValueRecord(Guid ruleId, Guid id, NewDataConfigurationRuleValue value) => new()
    {
        Id = id,
        DataConfigurationRuleId = ruleId,
        Kind = value.Kind!,
        Value = value.Value,
        Parameter = value.Parameter,
        Name = value.Name,
        Abbreviation = value.Abbreviation,
        Description = value.Description,
        Ordinal = value.Ordinal!.Value,
    };

    // The text of a value for the audit is the member its kind holds: the literal for a Literal and the parameter's name for a Parameter; null when that member is not stated.
    private static string? ValueText(string kind, string? literal, string? parameter) =>
        string.Equals(DataOptionValueKinds.ByName(kind).Member, "parameter", StringComparison.Ordinal) ? parameter : literal;

    private static string? ValueText(DataConfigurationRuleValue value) => ValueText(value.Kind, value.Value, value.Parameter);

    private static string? ValueText(DataConfigurationRuleValueRecord value) => ValueText(value.Kind, value.Value, value.Parameter);

    // The audit side of a change: the level an owner kind records at (an organization's own, or the tenant's for a workspace), and one entry for a member that changed.
    private static AdministrativeChangeEntry Entry(string changeKind, DataConfigurationRuleRecord rule, string? oldValue, string? newValue)
    {
        var organization = string.Equals(rule.OwnerKind, "Organization", StringComparison.Ordinal);
        return new AdministrativeChangeEntry(
            changeKind,
            ItemKind,
            rule.Id.ToString(),
            organization ? AdministrativeLevels.ByName("Organization") : AdministrativeLevels.ByName("Tenant"),
            organization ? rule.OwnerId : null,
            oldValue,
            newValue,
            null);
    }

    private static List<AdministrativeChangeEntry> Differences(DataConfigurationRule before, DataConfigurationRuleRecord after)
    {
        var entries = new List<AdministrativeChangeEntry>();
        void Note(string kind, string? was, string? now)
        {
            if (!string.Equals(was, now, StringComparison.Ordinal))
                entries.Add(Entry(kind, after, was, now));
        }

        Note("NameChanged", before.Name, after.Name);
        Note("AbbreviationChanged", before.Abbreviation, after.Abbreviation);
        Note("DescriptionChanged", before.Description, after.Description);
        Note("ColumnChanged", before.Column, after.Column);
        Note("PathChanged", DataConfigurationRuleRows.Joined(before.Path, before.Method), after.Path);
        Note("OwnerKindChanged", before.OwnerKind, after.OwnerKind);
        Note("OwnerChanged", before.OwnerId.ToString(), after.OwnerId.ToString());
        Note("CustodianChanged", before.CustodianUserId.ToString(), after.CustodianUserId.ToString());
        Note("RequiredPermissionChanged", before.RequiredPermission, after.RequiredPermission);
        return entries;
    }

    private static IEnumerable<IFilterNode> Scope(DataConfigurationRuleContainer target) =>
    [
        Equal("DataStore", target.DataStore),
        Equal("DataPath", target.DataPath),
        Equal("Container", target.Container),
    ];

    private static FilterCondition Equal(string field, object value) => new() { PropertyName = field, Operator = FilterOperators.ByName("Equal"), Value = value };

    private static FilterCondition In(string field, IReadOnlyList<Guid> values) => new() { PropertyName = field, Operator = FilterOperators.ByName("In"), Value = values };

    private static FilterExpression And(IReadOnlyList<IFilterNode> conditions) => new() { Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = conditions } };
}
