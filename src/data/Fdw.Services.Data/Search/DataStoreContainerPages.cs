using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Search;

/// <summary>
/// Reads the containers of all data stores one page at a time (FDW-2311): the page's rows of data.DataContainer in container-name order, and then the
/// path and the store each of them sits under, by reading the rows above the page only.
/// </summary>
/// <remarks>
/// A container that the caller cannot read the path or store of is left out of the page, as a field is in the field searches. The page asks for one row
/// more than it holds, which says whether another page follows.
/// <para>
/// What the container lists search is declared here (FDW-8144): the name and kind of a container, its own description, and the descriptions of its fields
/// and keys, which are described as owned by their data store and so are reached through the container's rows, joined by the key each of those tables
/// declares to the containers table. The search is a condition of the page's query,
/// and each row of the page reads its own description in that query; the description of the row past the page, which only says whether more follow, is not
/// looked at.
/// </para>
/// </remarks>
internal sealed class DataStoreContainerPages : IDataStoreContainerPages
{
    private const string Container = "DataContainer";
    private const string IdColumn = "Id";

    private static readonly string[] ByName = ["Name", "RowId"];

    private static readonly string[] SearchedColumns = ["Name", "TypeId"];

    // The tables of what a container contains that is described, each with its description type.
    private static readonly (string Table, string DescriptionType)[] ContainedTables =
    [
        ("DataContainerField", DataContainerFieldDescriptionType.OptionName),
        ("DataContainerKey", DataContainerKeyDescriptionType.OptionName),
    ];

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly string _dataStoreName;
    private readonly string _pathName;
    private readonly Func<string, ConfigurationRowReader> _readers;
    private readonly IDescriptionQueries _descriptions;
    private readonly ILogger<DataStoreContainerPages> _logger;

    public DataStoreContainerPages(
        IConfigurationGatewayProvider gateways, string dataStoreName, string pathName, IDescriptionQueries descriptions,
        ILogger<DataStoreContainerPages>? logger = null)
    {
        _logger = logger ?? NullLogger<DataStoreContainerPages>.Instance;
        _gateways = gateways;
        _dataStoreName = dataStoreName;
        _pathName = pathName;
        _descriptions = descriptions;
        _readers = name => new ConfigurationRowReader(gateways, dataStoreName, pathName, name, _logger.ForOwner<ConfigurationRowReader>());
    }

    public int MaxTake => _gateways.KeyChunkSize;

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<DataStoreContainerPage>> Page(
        IFilterNode? condition, DomainSearch? search, bool descriptions, int skip, int take, bool includeTotal, CancellationToken cancellationToken = default)
    {
        if (take < 1 || take > MaxTake || skip < 0)
        {
            return Failure.From(ConfigurationRowReaderLog<DataStoreContainerPages>.WindowRefused(_logger, Container, take, MaxTake));
        }

        var selected = await Selected(condition, search, descriptions, cancellationToken).ConfigureAwait(false);
        if (!selected.HasSucceeded(out var selectedValue))
        {
            return selected.PassUp<DataStoreContainerPage>();
        }

        var join = await OwnText(descriptions, cancellationToken).ConfigureAwait(false);
        if (!join.HasSucceeded(out var joinValue))
        {
            return join.PassUp<DataStoreContainerPage>();
        }

        var ownText = joinValue;
        var reader = _readers(Container);
        var rows = ownText is null
            ? await reader.Page(selectedValue, ByName, skip, take + 1, true, cancellationToken).ConfigureAwait(false)
            : await reader.JoinedPage(selectedValue, ByName, skip, take + 1, true, ownText, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is not { } read)
        {
            return rows.PassUp<DataStoreContainerPage>();
        }

        var entries = await Entries([.. read.Take(take)], ownText, cancellationToken).ConfigureAwait(false);
        if (!entries.HasSucceeded(out var entriesValue) || entriesValue is not { } shown)
        {
            return entries.PassUp<DataStoreContainerPage>();
        }

        var total = await Total(reader, selectedValue, includeTotal, cancellationToken).ConfigureAwait(false);
        if (!total.HasSucceeded(out var totalValue))
        {
            return total.PassUp<DataStoreContainerPage>();
        }

        DataStoreContainerPagesLog<DataStoreContainerPages>.Paged(_logger, shown.Count, skip, take);
        return Result<DataStoreContainerPage>.Succeeded(new DataStoreContainerPage(shown, read.Count > take, totalValue));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyCollection<Guid>>> Described(
        IReadOnlyCollection<Guid> containerIds, DomainSearch search, CancellationToken cancellationToken = default)
    {
        var matching = await Matching(search, cancellationToken).ConfigureAwait(false);
        if (!matching.HasSucceeded(out var matchingValue) || matchingValue is not { } described)
        {
            return matching.PassUp<IReadOnlyCollection<Guid>>();
        }

        var found = new HashSet<Guid>();
        if (described.Count == 0)
        {
            return Result<IReadOnlyCollection<Guid>>.Succeeded(found);
        }

        var reader = _readers(Container);
        foreach (var chunk in containerIds.Distinct().Chunk(_gateways.KeyChunkSize))
        {
            var among = new FilterCondition
            {
                PropertyName = IdColumn, Operator = FilterOperators.ByName("In"), Value = chunk.Cast<object?>().ToList(),
            };
            var rows = await reader.All(
                new FilterGroup { Operator = LogicalOperator.And, Nodes = [among, new FilterGroup { Operator = LogicalOperator.Or, Nodes = [.. described] }] },
                cancellationToken).ConfigureAwait(false);
            if (!rows.HasSucceeded(out var rowsValue) || rowsValue is not { } matched)
            {
                return rows.PassUp<IReadOnlyCollection<Guid>>();
            }

            foreach (var row in matched)
            {
                if (row.Identifier(IdColumn) is not { } id)
                {
                    return Failure.From(DataStoreContainerPagesLog<DataStoreContainerPages>.ColumnMissing(_logger, IdColumn));
                }

                found.Add(id);
            }
        }

        DataStoreContainerPagesLog<DataStoreContainerPages>.Described(_logger, found.Count, containerIds.Count);
        return Result<IReadOnlyCollection<Guid>>.Succeeded(found);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyDictionary<Guid, string>>> Descriptions(
        IReadOnlyCollection<Guid> containerIds, CancellationToken cancellationToken = default)
        => _descriptions.OwnTexts(DataContainerDescriptionType.OptionName, containerIds, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<IFilterNode>>> Matching(DomainSearch search, CancellationToken cancellationToken)
    {
        var contained = Contained();
        return !contained.HasSucceeded(out var containedValue) || containedValue is not { } rows
            ? contained.PassUp<IReadOnlyList<IFilterNode>>()
            : await _descriptions.MatchingWithRows(IdColumn, DataContainerDescriptionType.OptionName, rows, search, cancellationToken).ConfigureAwait(false);
    }

    // What a container contains that is described, each table joined by the one key it declares to the containers table. A table that declares no such key,
    // or more than one, fails: no column is assumed.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IReadOnlyList<DescribedRows>> Contained()
    {
        var gateway = _gateways.Get(_dataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } held)
        {
            return gateway.PassUp<IReadOnlyList<DescribedRows>>();
        }

        // A store or path that cannot be read declares no containers; a cancel or None of the containers' read passes up.
        if (held.DataStores.FirstOrDefault(store => string.Equals(store.Name, _dataStoreName, StringComparison.Ordinal)) is not { } heldStore)
        {
            return Failure.From(DataStoreContainerPagesLog<DataStoreContainerPages>.ContainersNotDeclared(_logger, Container, _dataStoreName));
        }

        // Why a cancel of the path is passed up apart (FDW-8864, r745 FDW074): IDataStore is implemented outside FDW, and a cancel is the caller's,
        // not a path that cannot be read.
        var path = heldStore.Path(_pathName);
        if (path.IsCancelled)
        {
            return path.PassUp<IReadOnlyList<DescribedRows>>();
        }

        if (!path.HasSucceeded(out var pathValue) || pathValue is null)
        {
            return path.Caused(DataStoreContainerPagesLog<DataStoreContainerPages>.ContainersNotDeclared(_logger, Container, _dataStoreName)).PassUp<IReadOnlyList<DescribedRows>>();
        }

        var containers = pathValue.Container(Container);
        if (containers.IsCancelled)
        {
            return containers.PassUp<IReadOnlyList<DescribedRows>>();
        }

        if (!containers.HasSucceeded(out var containersValue) || containersValue is not { } declared)
        {
            return containers.Caused(DataStoreContainerPagesLog<DataStoreContainerPages>.ContainersNotDeclared(_logger, Container, _dataStoreName)).PassUp<IReadOnlyList<DescribedRows>>();
        }

        var referencing = declared.ReferencingKeys;
        if (!referencing.HasSucceeded(out var referencingValue) || referencingValue is not { } bindings)
        {
            return referencing.PassUp<IReadOnlyList<DescribedRows>>();
        }

        var contained = new List<DescribedRows>();
        foreach (var (table, descriptionType) in ContainedTables)
        {
            var keys = bindings
                .Where(binding => string.Equals(binding.Owner.Name, table, StringComparison.Ordinal) && binding.Key.KeyFields.Count == 1)
                .ToList();
            if (keys.Count != 1 || keys[0].Key.KeyFields[0].ReferencedField is not { } referenced)
            {
                return Failure.From(DataStoreContainerPagesLog<DataStoreContainerPages>.ContainerKeyNotDeclared(_logger, table, Container, keys.Count));
            }

            contained.Add(new DescribedRows(table, referenced.Name, keys[0].Key.KeyFields[0].LocalField.Name, descriptionType));
        }

        return Result<IReadOnlyList<DescribedRows>>.Succeeded(contained);
    }

    // The join that reads each container's own description with its row; no join when the page is read without descriptions.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IJoinExpression?>> OwnText(bool descriptions, CancellationToken cancellationToken)
    {
        if (!descriptions)
        {
            return Result<IJoinExpression?>.NoValue();
        }

        var join = await _descriptions.OwnText(DataContainerDescriptionType.OptionName, IdColumn, cancellationToken).ConfigureAwait(false);
        return !join.HasSucceeded(out var joinValue) || joinValue is not { } stated
            ? join.PassUp<IJoinExpression?>()
            : Result<IJoinExpression?>.Succeeded(stated);
    }

    // How many containers the page's condition keeps in all; none when it was not asked for.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<int?>> Total(
        ConfigurationRowReader reader, IFilterNode? condition, bool includeTotal, CancellationToken cancellationToken)
    {
        if (!includeTotal)
        {
            return Result<int?>.NoValue();
        }

        var counted = await reader.Count(condition, cancellationToken).ConfigureAwait(false);
        return !counted.HasSucceeded(out var countedValue) ? counted.PassUp<int?>() : Result<int?>.Succeeded(countedValue);
    }

    // The condition a page's containers meet: the caller's, and the search, which a name or kind meets and, where descriptions apply, a description.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IFilterNode?>> Selected(
        IFilterNode? condition, DomainSearch? search, bool descriptions, CancellationToken cancellationToken)
    {
        if (search is null)
        {
            return condition is null ? Result<IFilterNode?>.NoValue() : Result<IFilterNode?>.Succeeded(condition);
        }

        List<IFilterNode> any =
        [
            .. SearchedColumns.Select(column => new FilterCondition { PropertyName = column, Operator = search.Match, Value = search.Text }),
        ];
        if (descriptions)
        {
            var matching = await Matching(search, cancellationToken).ConfigureAwait(false);
            if (!matching.HasSucceeded(out var matchingValue) || matchingValue is not { } described)
            {
                return matching.PassUp<IFilterNode?>();
            }

            any.AddRange(described);
        }

        var searched = new FilterGroup { Operator = LogicalOperator.Or, Nodes = any };
        return Result<IFilterNode?>.Succeeded(condition is null ? searched : new FilterGroup { Operator = LogicalOperator.And, Nodes = [condition, searched] });
    }

    // The entries of the page's rows: each with the names above it and, when the rows were read with it, its own description.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<DataStoreContainerEntry>>> Entries(
        List<ConfigurationRow> page, IJoinExpression? ownText, CancellationToken cancellationToken)
    {
        var chain = new ParentChain(_readers, Above, _gateways.KeyChunkSize, _logger.ForOwner<ParentChain>());
        var paths = page.Select(row => row.Number("DataPathRowId")).Where(key => key is not null).Select(key => key!.Value).ToList();
        var names = await chain.Names(paths, cancellationToken).ConfigureAwait(false);
        if (!names.HasSucceeded(out var namesValue))
        {
            return names.PassUp<List<DataStoreContainerEntry>>();
        }

        var entries = new List<DataStoreContainerEntry>();
        foreach (var row in page)
        {
            if (row.Number("DataPathRowId") is not { } path || !namesValue!.TryGetValue(path, out var above))
            {
                continue;
            }

            var entry = EntryOf(row, above);
            if (entry is null)
            {
                return Failure.From(DataStoreContainerPagesLog<DataStoreContainerPages>.ColumnMissing(_logger, "Id, Name, TypeId or ClassificationId"));
            }

            if (ownText is not null)
            {
                string? text = null;
                var taken = await _descriptions.Take(row.Columns, ownText, DataContainerDescriptionType.OptionName, entry.Id, read => text = read, cancellationToken).ConfigureAwait(false);
                if (!taken.IsSuccess)
                {
                    return taken.PassUp<List<DataStoreContainerEntry>>();
                }

                entry = entry with { Description = text };
            }

            entries.Add(entry);
        }

        return Result<List<DataStoreContainerEntry>>.Succeeded(entries);
    }

    // From a container's path up to the store: the path (named), the store's configuration row (which only points on), and the store (named).
    private static IReadOnlyList<RowHop> Above { get; } =
    [
        new RowHop("DataPath", "Name", "DataStoreConfigurationRowId", "Id"),
        new RowHop("DataStoreConfiguration", null, "DataStoreRowId"),
        new RowHop("DataStore", "Name", null, "Id"),
    ];

    // The entry of a container row and what is read above it, outermost first: the store's name and Id, then the path's name and Id. None when a row
    // lacks a column it needs.
    private static DataStoreContainerEntry? EntryOf(ConfigurationRow row, IReadOnlyList<string> above)
    {
        if (!Guid.TryParse(row.Text("Id"), out var id) || row.Text("Name") is not { } name || row.Text("TypeId") is not { } type
            || row.Number("ClassificationId") is not { } classification || above.Count != 4
            || !Guid.TryParse(above[1], out var storeId) || !Guid.TryParse(above[3], out var pathId))
        {
            return null;
        }

        return new DataStoreContainerEntry(id, storeId, above[0], pathId, above[2], name, type, checked((int)classification));
    }
}
