using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Options;
using Fdw.Data.Options.Logging;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Abstractions.DataOptionRows;
using Fdw.Services.Data.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.DataOptionRows;

/// <summary>
/// The option rows of a data store container (FDW-5664), held in the one options table the server settings
/// <see cref="SettingDefinitions.DataOptionsDataStore"/>, <see cref="SettingDefinitions.DataOptionsPath"/> and
/// <see cref="SettingDefinitions.DataOptionsContainer"/> name, read and written through the data gateway.
/// </summary>
/// <remarks>
/// Every request first resolves the three settings for the caller's tenant; one not set is a refusal naming it, and nothing is
/// assumed. Every read and write is filtered by the request's data store and container, so a row of another container is never
/// seen, changed or removed. An add and a remove check the whole request before anything is written.
/// </remarks>
public sealed class DataOptionRowService : IDataOptionRows
{
    private readonly ILogger<DataOptionRowService> _logger;
    private readonly IDataGatewayProvider _gateways;
    private readonly IDataStoreProvider _stores;
    private readonly IEffectiveSettingsProvider _settings;
    private readonly ITenantContext _tenant;

    /// <summary>Initializes a new instance of the <see cref="DataOptionRowService"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="gateways">Supplies the gateway every read and write is sent through.</param>
    /// <param name="stores">Builds a container, whose discovered fields a row's column is checked against.</param>
    /// <param name="settings">Where the options table is named.</param>
    /// <param name="tenant">The caller's tenant, whose own settings apply when it has them.</param>
    public DataOptionRowService(ILogger<DataOptionRowService>? logger, IDataGatewayProvider gateways, IDataStoreProvider stores, IEffectiveSettingsProvider settings, ITenantContext tenant)
    {
        _logger = logger ?? NullLogger<DataOptionRowService>.Instance;
        _gateways = gateways;
        _stores = stores;
        _settings = settings;
        _tenant = tenant;
    }

    private IDataGateway Gateway => _gateways.ByName(DataGatewayNames.Main);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataOptionRowsPage>> List(DataOptionRowsQuery query, CancellationToken cancellationToken = default)
    {
        var table = await OptionsTable(cancellationToken).ConfigureAwait(false);
        if (!table.HasSucceeded(out var tableValue) || tableValue is null)
            return table.PassUp<DataOptionRowsPage>();

        DataOptionRowsLog<DataOptionRowService>.Listing(_logger, query.Target.Container, query.Target.DataStore, query.Column ?? string.Empty, query.Skip, query.Take);

        List<IFilterNode> conditions = [.. Owned(query.Target)];
        if (!string.IsNullOrEmpty(query.Column))
            conditions.Add(Equal(DataOptionRowFields.Column, query.Column));

        var read = await Read(tableValue, conditions, new PagingExpression { Skip = query.Skip, Take = query.Take + 1 }, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is null)
            return read.PassUp<DataOptionRowsPage>();

        var hasMore = readValue.Count > query.Take;
        DataOptionRowsLog<DataOptionRowService>.Listed(_logger, Math.Min(readValue.Count, query.Take), query.Target.Container, hasMore);
        return Result<DataOptionRowsPage>.Succeeded(new DataOptionRowsPage { Items = [.. readValue.Take(query.Take)], HasMore = hasMore });
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataOptionRow?>> Get(DataOptionRowKey key, CancellationToken cancellationToken = default)
    {
        var table = await OptionsTable(cancellationToken).ConfigureAwait(false);
        if (!table.HasSucceeded(out var tableValue) || tableValue is null)
            return table.PassUp<DataOptionRow?>();

        var read = await Read(tableValue, [.. Owned(key.Target), Equal(DataOptionRowFields.Id, key.Id)], null, cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue) || readValue is null
            ? read.PassUp<DataOptionRow?>()
            : (readValue.FirstOrDefault()) is { } found ? Result<DataOptionRow?>.Succeeded(found) : Result<DataOptionRow?>.NoValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<DataOptionRow>>> Add(DataOptionRowsAddition addition, CancellationToken cancellationToken = default)
    {
        var table = await OptionsTable(cancellationToken).ConfigureAwait(false);
        if (!table.HasSucceeded(out var tableValue) || tableValue is null)
            return table.PassUp<IReadOnlyList<DataOptionRow>>();

        var target = addition.Target;
        if (addition.Rows.Count == 0)
            return Failure.From(DataOptionRowsLog<DataOptionRowService>.NoRowsToAdd(_logger, target.Container));

        var fields = await DiscoveredFields(target, cancellationToken).ConfigureAwait(false);
        if (!fields.HasSucceeded(out var fieldsValue) || fieldsValue is null)
            return fields.PassUp<IReadOnlyList<DataOptionRow>>();

        var stated = Stated(addition, fieldsValue);
        if (!stated.HasSucceeded(out var statedValue) || statedValue is null)
            return stated.PassUp<IReadOnlyList<DataOptionRow>>();

        var stored = await Duplicates(tableValue, target, statedValue, cancellationToken).ConfigureAwait(false);
        if (!stored.IsSuccess)
            return stored.PassUp<IReadOnlyList<DataOptionRow>>();

        var written = await Gateway.Execute<int>(
            new InsertCommand<Dictionary<string, object?>>(statedValue.Select(Record).ToList()), tableValue, cancellationToken).ConfigureAwait(false);
        if (!written.HasSucceeded(out _))
        {
            DataOptionRowsLog<DataOptionRowService>.OptionsTableRefusedWrite(_logger, "add", tableValue.Container, tableValue.DataStore);
            return written.PassUp<IReadOnlyList<DataOptionRow>>();
        }

        DataOptionRowsLog<DataOptionRowService>.Added(_logger, statedValue.Count, target.Container, target.DataStore);
        return Result<IReadOnlyList<DataOptionRow>>.Succeeded(statedValue);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataOptionRow>> Change(DataOptionRowChange change, CancellationToken cancellationToken = default)
    {
        var key = change.Key;
        if (ChangeRefusal(change) is { } refused)
            return Failure.From(refused);

        var table = await OptionsTable(cancellationToken).ConfigureAwait(false);
        if (!table.HasSucceeded(out var tableValue) || tableValue is null)
            return table.PassUp<DataOptionRow>();

        var found = await Get(key, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<DataOptionRow>();

        if (foundValue is not { } existing)
            return Failure.From(DataOptionRowsLog<DataOptionRowService>.RowNotFound(_logger, key.Id, key.Target.Container));

        var changed = Changed(existing, change);
        if (!changed.HasSucceeded(out var changedValue) || changedValue is null)
            return changed;

        if (change.Value is not null && !string.Equals(change.Value, existing.Value, StringComparison.Ordinal))
        {
            var stored = await Duplicates(tableValue, key.Target, [changedValue], cancellationToken).ConfigureAwait(false);
            if (!stored.IsSuccess)
                return stored.PassUp<DataOptionRow>();
        }

        return await Write(tableValue, change, changedValue, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<int>> Remove(DataOptionRowsRemoval removal, CancellationToken cancellationToken = default)
    {
        var target = removal.Target;
        if (removal.Ids.Count == 0)
            return Failure.From(DataOptionRowsLog<DataOptionRowService>.NoIdsToRemove(_logger, target.Container));

        var table = await OptionsTable(cancellationToken).ConfigureAwait(false);
        if (!table.HasSucceeded(out var tableValue) || tableValue is null)
            return table.PassUp<int>();

        var ids = removal.Ids.Distinct().ToList();
        var idCondition = new FilterCondition { PropertyName = DataOptionRowFields.Id, Operator = FilterOperators.ByName("In"), Value = ids.Cast<object?>().ToList() };
        var held = await Read(tableValue, [.. Owned(target), idCondition], null, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue) || heldValue is null)
            return held.PassUp<int>();

        var missing = ids.Except(heldValue.Select(row => row.Id)).ToList();
        if (missing.Count > 0)
            return Failure.From(DataOptionRowsLog<DataOptionRowService>.IdsNotInContainer(_logger, string.Join(", ", missing), target.Container));

        var removed = await Gateway.Execute<int>(new DeleteCommand { Filter = And([.. Owned(target), idCondition]) }, tableValue, cancellationToken).ConfigureAwait(false);
        if (!removed.HasSucceeded(out var removedValue))
        {
            DataOptionRowsLog<DataOptionRowService>.OptionsTableRefusedWrite(_logger, "remove", tableValue.Container, tableValue.DataStore);
            return removed;
        }

        DataOptionRowsLog<DataOptionRowService>.Removed(_logger, removedValue, target.Container);
        return removed;
    }

    [ReturnsResultCodeRange(21673, 21674)]
    private IGenericMessage? ChangeRefusal(DataOptionRowChange change)
    {
        if (change.Option is null && change.Active is null && change.Value is null)
            return DataOptionRowsLog<DataOptionRowService>.NothingToChange(_logger, change.Key.Id);

        return change.Value is not null && string.IsNullOrWhiteSpace(change.Value) ? DataOptionRowsLog<DataOptionRowService>.NewValueEmpty(_logger, change.Key.Id) : null;
    }

    // One update of the fields the change states, of that row of that container; no row updated means it is not there now.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DataOptionRow>> Write(DataStoreTarget table, DataOptionRowChange change, DataOptionRow changed, CancellationToken cancellationToken)
    {
        var key = change.Key;
        var stated = Stated(change, changed);
        var updated = await Gateway.Execute<int>(
            new UpdateCommand<Dictionary<string, object?>>(stated) { Filter = And([.. Owned(key.Target), Equal(DataOptionRowFields.Id, key.Id)]), Sets = [.. stated.Keys] },
            table,
            cancellationToken).ConfigureAwait(false);
        if (!updated.HasSucceeded(out var updatedValue))
        {
            DataOptionRowsLog<DataOptionRowService>.OptionsTableRefusedWrite(_logger, "change", table.Container, table.DataStore);
            return updated.PassUp<DataOptionRow>();
        }

        if (updatedValue == 0)
            return Failure.From(DataOptionRowsLog<DataOptionRowService>.RowNotFound(_logger, key.Id, key.Target.Container));

        DataOptionRowsLog<DataOptionRowService>.Changed(_logger, key.Id, key.Target.Container);
        return Result<DataOptionRow>.Succeeded(changed);
    }

    // The options table the three settings name, as they resolve for the caller's tenant; the first one not set is the refusal.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<DataStoreTarget>> OptionsTable(CancellationToken cancellationToken)
    {
        string[] names = [SettingDefinitions.DataOptionsDataStore, SettingDefinitions.DataOptionsPath, SettingDefinitions.DataOptionsContainer];
        var values = new List<string>();
        foreach (var name in names)
        {
            var read = await _settings.Read<string>(name, _tenant.TenantId, null, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue) || readValue is not { } found)
                return read.PassUp<DataStoreTarget>();

            if (!found.TryGetValue(out var value) || string.IsNullOrWhiteSpace(value))
                return Failure.From(DataOptionRowsLog<DataOptionRowService>.OptionsTableNotNamed(_logger, name));

            values.Add(value);
        }

        return Result<DataStoreTarget>.Succeeded(new DataStoreTarget(values[0], values[1], values[2]));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<DataOptionRow>>> Read(DataStoreTarget table, IReadOnlyList<IFilterNode> conditions, PagingExpression? paging, CancellationToken cancellationToken)
    {
        var command = new QueryCommand<Dictionary<string, object?>>
        {
            Filter = And(conditions),
            Ordering = new OrderingExpression
            {
                OrderedFields =
                [
                    new OrderedField { PropertyName = DataOptionRowFields.Column, Direction = SortDirections.Ascending },
                    new OrderedField { PropertyName = DataOptionRowFields.Value, Direction = SortDirections.Ascending },
                ],
            },
            Paging = paging,
        };

        var rows = await Gateway.Execute<IEnumerable<Dictionary<string, object?>>>(command, table, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
        {
            DataOptionRowsLog<DataOptionRowService>.OptionsTableUnreadable(_logger, table.Container, table.Path ?? string.Empty, table.DataStore);
            return rows.PassUp<List<DataOptionRow>>();
        }

        var read = new List<DataOptionRow>();
        foreach (var row in rowsValue)
        {
            var parsed = StoredRow.Read(row, _logger);
            if (!parsed.HasSucceeded(out var parsedValue) || parsedValue is null)
                return parsed.PassUp<List<DataOptionRow>>();

            read.Add(parsedValue);
        }

        return Result<List<DataOptionRow>>.Succeeded(read);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<HashSet<string>>> DiscoveredFields(DataOptionRowsContainer target, CancellationToken cancellationToken)
    {
        var container = await _stores.Get(target.DataStore, target.Path, target.Container, cancellationToken).ConfigureAwait(false);
        if (!container.HasSucceeded(out var containerValue) || containerValue is null)
        {
            DataOptionRowsLog<DataOptionRowService>.ContainerUnreachable(_logger, target.Container, target.Path, target.DataStore);
            return container.PassUp<HashSet<string>>();
        }

        return Result<HashSet<string>>.Succeeded(new HashSet<string>(containerValue.Schema.Fields.Select(field => field.Name), StringComparer.OrdinalIgnoreCase));
    }

    // Each row as it will be stored, or the refusal of the first row that cannot be: positions count from 1, as a person reads them.
    [ReturnsResultCodes(21677, 30000, 31000, 31670, 90002, 91010)]
    [ReturnsResultCodeRange(21671, 21672)]
    private Result<List<DataOptionRow>> Stated(DataOptionRowsAddition addition, HashSet<string> fields)
    {
        var target = addition.Target;
        var pairs = new HashSet<(string Column, string Value)>();
        var rows = new List<DataOptionRow>();
        for (var index = 0; index < addition.Rows.Count; index++)
        {
            var row = addition.Rows[index];
            var position = index + 1;
            if (string.IsNullOrWhiteSpace(row.Value))
                return Failure.From(DataOptionRowsLog<DataOptionRowService>.ValueEmpty(_logger, position));

            if (row.Active is not { } active)
                return Failure.From(DataOptionRowsLog<DataOptionRowService>.ActiveNotStated(_logger, position));

            if (!fields.Contains(row.Column))
                return Refused<List<DataOptionRow>>(DataOptionRowsLog<DataOptionRowService>.ColumnNotDiscovered(_logger, row.Column, target.Container, target.DataStore), position);

            var resolved = Resolve(row.OptionType, row.Option);
            if (!resolved.HasSucceeded(out var resolvedValue))
                return Refused<List<DataOptionRow>>(resolved.PassUp(), position);

            var (optionType, option) = resolvedValue;

            var column = fields.First(field => string.Equals(field, row.Column, StringComparison.OrdinalIgnoreCase));
            if (!pairs.Add((column.ToUpperInvariant(), row.Value)))
                return Failure.From(DataOptionRowsLog<DataOptionRowService>.PairTwiceInAdd(_logger, position, column, row.Value));

            rows.Add(new DataOptionRow
            {
                Id = Guid.CreateVersion7(),
                DataStore = target.DataStore,
                Container = target.Container,
                Column = column,
                Value = row.Value,
                OptionType = optionType,
                Option = option,
                Active = active,
            });
        }

        return Result<List<DataOptionRow>>.Succeeded(rows);
    }

    // The option type and option by their registered names, so a stored row names them as DataOptions does.
    [ReturnsResultCodes(30000, 31000)]
    private Result<(string OptionType, string Option)> Resolve(string optionType, string option)
    {
        var type = DataOptions.All().FirstOrDefault(candidate => !ReferenceEquals(candidate, DataOptions.NotFound) && string.Equals(candidate.Name, optionType, StringComparison.Ordinal));
        if (type is null)
            return Failure.From(DataOptionLog<DataOptionRowService>.OptionTypeNotFound(_logger, optionType));

        var named = type.Options.FirstOrDefault(candidate => string.Equals(candidate.Name, option, StringComparison.Ordinal));
        return named is null
            ? Failure.From(DataOptionLog<DataOptionRowService>.OptionNotFound(_logger, optionType, option))
            : Result<(string, string)>.Succeeded((type.Name, named.Name));
    }

    // One read of the stored rows that could clash: the request's columns and values in this container (FDW-7071: the answer is a result). A success when nothing
    // clashes; the first clash is the refusal; the read passed up whole when it did not succeed.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Duplicates(DataStoreTarget table, DataOptionRowsContainer target, List<DataOptionRow> rows, CancellationToken cancellationToken)
    {
        IFilterNode[] conditions =
        [
            .. Owned(target),
            new FilterCondition { PropertyName = DataOptionRowFields.Column, Operator = FilterOperators.ByName("In"), Value = rows.Select(r => (object?)r.Column).Distinct().ToList() },
            new FilterCondition { PropertyName = DataOptionRowFields.Value, Operator = FilterOperators.ByName("In"), Value = rows.Select(r => (object?)r.Value).Distinct().ToList() },
        ];
        var stored = await Read(table, conditions, null, cancellationToken).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var storedValue) || storedValue is null)
            return stored.PassUp<List<DataOptionRow>>().WithoutValue();

        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (storedValue.Any(held => held.Id != row.Id && string.Equals(held.Column, row.Column, StringComparison.OrdinalIgnoreCase) && string.Equals(held.Value, row.Value, StringComparison.Ordinal)))
            {
                var clash = DataOptionRowsLog<DataOptionRowService>.PairAlreadyStored(_logger, row.Column, row.Value, target.Container);
                return rows.Count == 1 ? Failure.From(clash) : Failure.From([clash, DataOptionRowsLog<DataOptionRowService>.RowRefused(_logger, index + 1)]);
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodes(30000, 31000, 91010)]
    private Result<DataOptionRow> Changed(DataOptionRow existing, DataOptionRowChange change)
    {
        var option = existing.Option;
        if (change.Option is not null)
        {
            var resolved = Resolve(existing.OptionType, change.Option);
            if (!resolved.HasSucceeded(out var resolvedValue))
                return resolved.PassUp<DataOptionRow>();

            option = resolvedValue.Option;
        }

        return Result<DataOptionRow>.Succeeded(new DataOptionRow
        {
            Id = existing.Id,
            DataStore = existing.DataStore,
            Container = existing.Container,
            Column = existing.Column,
            Value = change.Value ?? existing.Value,
            OptionType = existing.OptionType,
            Option = option,
            Active = change.Active ?? existing.Active,
        });
    }

    // Only the fields the change states are set; the others are not in the record, so the update leaves them as they are.
    private static Dictionary<string, object?> Stated(DataOptionRowChange change, DataOptionRow changed)
    {
        var record = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (change.Option is not null)
            record[DataOptionRowFields.Option] = changed.Option;

        if (change.Active is not null)
            record[DataOptionRowFields.Active] = changed.Active;

        if (change.Value is not null)
            record[DataOptionRowFields.Value] = changed.Value;

        return record;
    }

    private static Dictionary<string, object?> Record(DataOptionRow row) => new(StringComparer.Ordinal)
    {
        [DataOptionRowFields.Id] = row.Id,
        [DataOptionRowFields.DataStore] = row.DataStore,
        [DataOptionRowFields.Container] = row.Container,
        [DataOptionRowFields.Column] = row.Column,
        [DataOptionRowFields.Value] = row.Value,
        [DataOptionRowFields.OptionType] = row.OptionType,
        [DataOptionRowFields.Option] = row.Option,
        [DataOptionRowFields.Active] = row.Active,
    };

    [ReturnsResultCodes(91010)]
    [ReturnsCodesOfArgument(nameof(reason))]
    private Result<T> Refused<T>(IGenericMessage reason, int position)
        => Failure.From([reason, DataOptionRowsLog<DataOptionRowService>.RowRefused(_logger, position)]);

    // A refusal received from a check is carried whole, with the row it refuses after its messages.
    [ReturnsResultCodes(91010)]
    [ReturnsCodesOfArgument(nameof(refusal))]
    private Result<T> Refused<T>(Result refusal, int position)
        => refusal.Caused(DataOptionRowsLog<DataOptionRowService>.RowRefused(_logger, position)).PassUp<T>();

    private static IFilterNode[] Owned(DataOptionRowsContainer target) =>
    [
        Equal(DataOptionRowFields.DataStore, target.DataStore),
        Equal(DataOptionRowFields.Container, target.Container),
    ];

    private static FilterCondition Equal(string field, object value)
        => new() { PropertyName = field, Operator = FilterOperators.ByName("Equal"), Value = value };

    private static FilterExpression And(IReadOnlyList<IFilterNode> conditions)
        => new() { Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = conditions } };
}
