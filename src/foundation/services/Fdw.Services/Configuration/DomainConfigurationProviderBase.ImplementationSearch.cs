using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Conventions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Configuration;

// What a domain query asks of the implementation tables: a list search's fields (FDW-8168) and a caller's own conditions (FDW-10475). Each table a provider registered on this domain declares is found by name in
// the domain's store and joined by the one key it declares that references the domain table.
public abstract partial class DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>
{
    private const string CurrentField = "IsCurrent";
    private const string DeletedField = "IsDeleted";

    /// <summary>
    /// Checks that each implementation table a provider registered on this domain declares a search of can be joined: declared exactly once in the domain's data
    /// store, with exactly one key that references the domain table (FDW-8168). A domain's registration calls it at Initialize, once its providers are registered.
    /// </summary>
    /// <returns>Success, or the coded failure that names the table and what it lacks.</returns>
    public IGenericResult ImplementationSearchesDeclared()
    {
        var searches = ImplementationSearches();
        return searches.IsFailure ? searches : GenericResult.Success();
    }

    /// <summary>
    /// The filter a domain query selects members by, when what it asks for is held in the fields of their implementation tables (FDW-10475): a member is selected when a
    /// current row of an attached implementation's table, joined by the key that table declares, meets every condition.
    /// </summary>
    /// <param name="conditions">The conditions on the implementation row's fields.</param>
    /// <returns>The filter, or the failure that names the table and what it lacks.</returns>
    public IGenericResult<IFilterNode> ImplementationRows(IReadOnlyList<IFilterNode> conditions)
    {
        var containers = StoreContainers();
        if (containers.IsFailure || containers.Value is not { } declared)
            return containers.ToNewResult<IFilterNode>();

        var nodes = new List<IFilterNode>();
        foreach (var name in _implementations.Values.Select(provider => provider.ContainerName).Distinct(StringComparer.Ordinal))
        {
            var table = Resolved(name, [], declared);
            if (table.IsFailure || table.Value is not { } resolved)
                return table.ToNewResult<IFilterNode>();

            nodes.Add(CurrentRows(resolved, conditions));
        }

        return nodes.Count == 0
            ? GenericResult<IFilterNode>.Failure(DefaultConfigurationProviderLog.NoImplementationProvider(_logger, typeof(TDomain).Name, LogPlaceholders.None))
            : GenericResult<IFilterNode>.Success(nodes.Count == 1 ? nodes[0] : new FilterGroup { Operator = LogicalOperator.Or, Nodes = nodes });
    }

    // A current row of the table, joined to the domain row, that meets every condition.
    private static RelatedRowsFilter CurrentRows(ConfigurationImplementationSearch table, IReadOnlyList<IFilterNode> conditions) => new()
    {
        TargetContainerName = table.Container,
        KeyConditions = table.KeyConditions,
        TargetFilter = new FilterGroup
        {
            Operator = LogicalOperator.And,
            Nodes = [Equal(CurrentField, true), Equal(DeletedField, false), .. conditions],
        },
    };

    // The containers of the domain's data store.
    private IGenericResult<IReadOnlyList<IDataContainer>> StoreContainers()
    {
        var gateway = _gatewayProvider.Get(DataStoreName);
        if (gateway.IsFailure || gateway.Value is not { } store)
            return gateway.ToNewResult<IReadOnlyList<IDataContainer>>();

        return GenericResult<IReadOnlyList<IDataContainer>>.Success(
        [
            .. store.DataStores
                .Where(dataStore => string.Equals(dataStore.Name, DataStoreName, StringComparison.Ordinal))
                .SelectMany(dataStore => dataStore.Paths)
                .SelectMany(path => path.Containers),
        ]);
    }

    // The conditions that find the searched text in the declared fields of each implementation table: a current row of that table, joined to the domain row.
    private IGenericResult<IReadOnlyList<IFilterNode>> ImplementationSearchNodes(DomainSearch search)
    {
        var searches = ImplementationSearches();
        if (searches.IsFailure || searches.Value is not { } tables)
            return searches.ToNewResult<IReadOnlyList<IFilterNode>>();

        return GenericResult<IReadOnlyList<IFilterNode>>.Success(
        [
            .. tables.Where(table => table.Fields.Count > 0).Select(table => CurrentRows(table,
            [
                new FilterGroup
                {
                    Operator = LogicalOperator.Or,
                    Nodes = [.. table.Fields.Select(field => new FilterCondition { PropertyName = field, Operator = search.Match, Value = search.Text })],
                },
            ])),
        ]);
    }

    // The implementation tables the registered providers declare, each once, resolved against the domain's store.
    private IGenericResult<IReadOnlyList<ConfigurationImplementationSearch>> ImplementationSearches()
    {
        var declared = _implementations.Values.OfType<IImplementationListSearch>()
            .GroupBy(search => search.ContainerName, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();
        if (declared.Count == 0)
            return GenericResult<IReadOnlyList<ConfigurationImplementationSearch>>.Success([]);

        var containers = StoreContainers();
        if (containers.IsFailure || containers.Value is not { } stored)
            return containers.ToNewResult<IReadOnlyList<ConfigurationImplementationSearch>>();

        var tables = new List<ConfigurationImplementationSearch>();
        foreach (var search in declared)
        {
            var table = Resolved(search.ContainerName, search.SearchedFields, stored);
            if (table.IsFailure || table.Value is not { } resolved)
                return table.ToNewResult<IReadOnlyList<ConfigurationImplementationSearch>>();
            tables.Add(resolved);
        }

        return GenericResult<IReadOnlyList<ConfigurationImplementationSearch>>.Success(tables);
    }

    // A related table is found by name in the store, so the name must be declared once; the join is the one key of that table that references the domain table.
    private IGenericResult<ConfigurationImplementationSearch> Resolved(string containerName, IReadOnlyList<string> fields, IReadOnlyList<IDataContainer> containers)
    {
        var named = containers.Where(container => string.Equals(container.Name, containerName, StringComparison.Ordinal)).ToList();
        if (named.Count != 1)
            return GenericResult<ConfigurationImplementationSearch>.Failure(DefaultConfigurationProviderLog.ImplementationSearchContainerNotDeclared(
                _logger, typeof(TDomain).Name, containerName, DataStoreName, named.Count));

        var references = named[0].Keys
            .Where(key => key.ReferencedContainer is { } referenced
                && string.Equals(referenced.Name, _commands.TableName, StringComparison.Ordinal)
                && key.KeyFields.Count > 0
                && key.KeyFields.All(field => field.ReferencedField is not null))
            .ToList();
        if (references.Count != 1)
            return GenericResult<ConfigurationImplementationSearch>.Failure(DefaultConfigurationProviderLog.ImplementationSearchKeyNotDeclared(
                _logger, typeof(TDomain).Name, containerName, _commands.TableName, references.Count));

        return GenericResult<ConfigurationImplementationSearch>.Success(new ConfigurationImplementationSearch(
            containerName,
            [.. references[0].KeyFields.Select(field => (field.ReferencedField!.Name, field.LocalField.Name))],
            fields));
    }

    private static FilterCondition Equal(string field, object value)
        => new() { PropertyName = field, Operator = FilterOperators.ByName("Equal"), Value = value };
}
