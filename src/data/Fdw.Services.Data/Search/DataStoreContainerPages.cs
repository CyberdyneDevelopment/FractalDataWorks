using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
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
    private readonly ILogger _logger;

    public DataStoreContainerPages(
        IConfigurationGatewayProvider gateways, string dataStoreName, string pathName, IDescriptionQueries descriptions,
        ILogger<DataStoreContainerPages>? logger = null)
    {
        _logger = logger ?? NullLogger<DataStoreContainerPages>.Instance;
        _gateways = gateways;
        _dataStoreName = dataStoreName;
        _pathName = pathName;
        _descriptions = descriptions;
        _readers = name => new ConfigurationRowReader(gateways, dataStoreName, pathName, name, _logger);
    }

    public int MaxTake => _gateways.KeyChunkSize;

    public async Task<IGenericResult<DataStoreContainerPage>> Page(
        IFilterNode? condition, DomainSearch? search, bool descriptions, int skip, int take, bool includeTotal, CancellationToken cancellationToken = default)
    {
        if (take < 1 || take > MaxTake || skip < 0)
        {
            return GenericResult<DataStoreContainerPage>.Failure(ConfigurationRowReaderLog.WindowRefused(_logger, Container, take, MaxTake));
        }

        var selected = await Selected(condition, search, descriptions, cancellationToken).ConfigureAwait(false);
        if (selected.IsFailure)
        {
            return selected.ToNewResult<DataStoreContainerPage>();
        }

        var join = await OwnText(descriptions, cancellationToken).ConfigureAwait(false);
        if (join.IsFailure)
        {
            return join.ToNewResult<DataStoreContainerPage>();
        }

        var ownText = join.Value;
        var reader = _readers(Container);
        var rows = ownText is null
            ? await reader.Page(selected.Value, ByName, skip, take + 1, true, cancellationToken).ConfigureAwait(false)
            : await reader.JoinedPage(selected.Value, ByName, skip, take + 1, true, ownText, cancellationToken).ConfigureAwait(false);
        if (rows.IsFailure || rows.Value is not { } read)
        {
            return rows.ToNewResult<DataStoreContainerPage>();
        }

        var entries = await Entries([.. read.Take(take)], ownText, cancellationToken).ConfigureAwait(false);
        if (entries.IsFailure || entries.Value is not { } shown)
        {
            return entries.ToNewResult<DataStoreContainerPage>();
        }

        var total = await Total(reader, selected.Value, includeTotal, cancellationToken).ConfigureAwait(false);
        if (total.IsFailure)
        {
            return total.ToNewResult<DataStoreContainerPage>();
        }

        DataStoreContainerPagesLog.Paged(_logger, shown.Count, skip, take);
        return GenericResult<DataStoreContainerPage>.Success(new DataStoreContainerPage(shown, read.Count > take, total.Value));
    }

    public async Task<IGenericResult<IReadOnlyCollection<Guid>>> Described(
        IReadOnlyCollection<Guid> containerIds, DomainSearch search, CancellationToken cancellationToken = default)
    {
        var matching = await Matching(search, cancellationToken).ConfigureAwait(false);
        if (matching.IsFailure || matching.Value is not { } described)
        {
            return matching.ToNewResult<IReadOnlyCollection<Guid>>();
        }

        var found = new HashSet<Guid>();
        if (described.Count == 0)
        {
            return GenericResult<IReadOnlyCollection<Guid>>.Success(found);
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
            if (rows.IsFailure || rows.Value is not { } matched)
            {
                return rows.ToNewResult<IReadOnlyCollection<Guid>>();
            }

            foreach (var row in matched)
            {
                if (row.Identifier(IdColumn) is not { } id)
                {
                    return GenericResult<IReadOnlyCollection<Guid>>.Failure(DataStoreContainerPagesLog.ColumnMissing(_logger, IdColumn));
                }

                found.Add(id);
            }
        }

        DataStoreContainerPagesLog.Described(_logger, found.Count, containerIds.Count);
        return GenericResult<IReadOnlyCollection<Guid>>.Success(found);
    }

    public Task<IGenericResult<IReadOnlyDictionary<Guid, string>>> Descriptions(
        IReadOnlyCollection<Guid> containerIds, CancellationToken cancellationToken = default)
        => _descriptions.OwnTexts(DataContainerDescriptionType.OptionName, containerIds, cancellationToken);

    private async Task<IGenericResult<IReadOnlyList<IFilterNode>>> Matching(DomainSearch search, CancellationToken cancellationToken)
    {
        var contained = Contained();
        return contained.IsFailure || contained.Value is not { } rows
            ? contained.ToNewResult<IReadOnlyList<IFilterNode>>()
            : await _descriptions.MatchingWithRows(IdColumn, DataContainerDescriptionType.OptionName, rows, search, cancellationToken).ConfigureAwait(false);
    }

    // What a container contains that is described, each table joined by the one key it declares to the containers table. A table that declares no such key,
    // or more than one, fails: no column is assumed.
    private IGenericResult<IReadOnlyList<DescribedRows>> Contained()
    {
        var gateway = _gateways.Get(_dataStoreName);
        if (gateway.IsFailure || gateway.Value is not { } held)
        {
            return gateway.ToNewResult<IReadOnlyList<DescribedRows>>();
        }

        var path = held.DataStores
            .FirstOrDefault(store => string.Equals(store.Name, _dataStoreName, StringComparison.Ordinal))?
            .Path(_pathName);
        var containers = path is { IsSuccess: true, Value: not null } ? path.Value.Container(Container) : null;
        if (containers is null || containers.IsFailure || containers.Value is not { } declared)
        {
            return GenericResult<IReadOnlyList<DescribedRows>>.Failure(DataStoreContainerPagesLog.ContainersNotDeclared(_logger, Container, _dataStoreName));
        }

        var referencing = declared.ReferencingKeys;
        if (referencing.IsFailure || referencing.Value is not { } bindings)
        {
            return referencing.ToNewResult<IReadOnlyList<DescribedRows>>();
        }

        var contained = new List<DescribedRows>();
        foreach (var (table, descriptionType) in ContainedTables)
        {
            var keys = bindings
                .Where(binding => string.Equals(binding.Owner.Name, table, StringComparison.Ordinal) && binding.Key.KeyFields.Count == 1)
                .ToList();
            if (keys.Count != 1 || keys[0].Key.KeyFields[0].ReferencedField is not { } referenced)
            {
                return GenericResult<IReadOnlyList<DescribedRows>>.Failure(
                    DataStoreContainerPagesLog.ContainerKeyNotDeclared(_logger, table, Container, keys.Count));
            }

            contained.Add(new DescribedRows(table, referenced.Name, keys[0].Key.KeyFields[0].LocalField.Name, descriptionType));
        }

        return GenericResult<IReadOnlyList<DescribedRows>>.Success(contained);
    }

    // The join that reads each container's own description with its row; no join when the page is read without descriptions.
    private async Task<IGenericResult<IJoinExpression?>> OwnText(bool descriptions, CancellationToken cancellationToken)
    {
        if (!descriptions)
        {
            return GenericResult<IJoinExpression?>.Success(null);
        }

        var join = await _descriptions.OwnText(DataContainerDescriptionType.OptionName, IdColumn, cancellationToken).ConfigureAwait(false);
        return join.IsFailure || join.Value is not { } stated
            ? join.ToNewResult<IJoinExpression?>()
            : GenericResult<IJoinExpression?>.Success(stated);
    }

    // How many containers the page's condition keeps in all; none when it was not asked for.
    private static async Task<IGenericResult<int?>> Total(
        ConfigurationRowReader reader, IFilterNode? condition, bool includeTotal, CancellationToken cancellationToken)
    {
        if (!includeTotal)
        {
            return GenericResult<int?>.Success(null);
        }

        var counted = await reader.Count(condition, cancellationToken).ConfigureAwait(false);
        return counted.IsFailure ? counted.ToNewResult<int?>() : GenericResult<int?>.Success(counted.Value);
    }

    // The condition a page's containers meet: the caller's, and the search, which a name or kind meets and, where descriptions apply, a description.
    private async Task<IGenericResult<IFilterNode?>> Selected(
        IFilterNode? condition, DomainSearch? search, bool descriptions, CancellationToken cancellationToken)
    {
        if (search is null)
        {
            return GenericResult<IFilterNode?>.Success(condition);
        }

        List<IFilterNode> any =
        [
            .. SearchedColumns.Select(column => new FilterCondition { PropertyName = column, Operator = search.Match, Value = search.Text }),
        ];
        if (descriptions)
        {
            var matching = await Matching(search, cancellationToken).ConfigureAwait(false);
            if (matching.IsFailure || matching.Value is not { } described)
            {
                return matching.ToNewResult<IFilterNode?>();
            }

            any.AddRange(described);
        }

        var searched = new FilterGroup { Operator = LogicalOperator.Or, Nodes = any };
        return GenericResult<IFilterNode?>.Success(
            condition is null ? searched : new FilterGroup { Operator = LogicalOperator.And, Nodes = [condition, searched] });
    }

    // The entries of the page's rows: each with the names above it and, when the rows were read with it, its own description.
    private async Task<IGenericResult<List<DataStoreContainerEntry>>> Entries(
        List<ConfigurationRow> page, IJoinExpression? ownText, CancellationToken cancellationToken)
    {
        var chain = new ParentChain(_readers, Above, _gateways.KeyChunkSize, _logger);
        var paths = page.Select(row => row.Number("DataPathRowId")).Where(key => key is not null).Select(key => key!.Value).ToList();
        var names = await chain.Names(paths, cancellationToken).ConfigureAwait(false);
        if (names.IsFailure)
        {
            return names.ToNewResult<List<DataStoreContainerEntry>>();
        }

        var entries = new List<DataStoreContainerEntry>();
        foreach (var row in page)
        {
            if (row.Number("DataPathRowId") is not { } path || !names.Value!.TryGetValue(path, out var above))
            {
                continue;
            }

            var entry = EntryOf(row, above);
            if (entry is null)
            {
                return GenericResult<List<DataStoreContainerEntry>>.Failure(
                    DataStoreContainerPagesLog.ColumnMissing(_logger, "Id, Name, TypeId or ClassificationId"));
            }

            if (ownText is not null)
            {
                string? text = null;
                var taken = await _descriptions.Take(row.Columns, ownText, DataContainerDescriptionType.OptionName, entry.Id, read => text = read, cancellationToken).ConfigureAwait(false);
                if (taken.IsFailure)
                {
                    return taken.ToNewResult<List<DataStoreContainerEntry>>();
                }

                entry = entry with { Description = text };
            }

            entries.Add(entry);
        }

        return GenericResult<List<DataStoreContainerEntry>>.Success(entries);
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
