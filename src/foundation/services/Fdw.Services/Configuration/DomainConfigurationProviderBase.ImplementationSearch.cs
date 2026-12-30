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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result ImplementationSearchesDeclared()
    {
        var searches = ImplementationSearches();
        return !searches.HasSucceeded(out _) ? searches.PassUp() : Result.Succeeded();
    }

    /// <summary>
    /// The filter a domain query selects members by, when what it asks for is held in the fields of their implementation tables (FDW-10475): a member is selected when a
    /// current row of an attached implementation's table, joined by the key that table declares, meets every condition.
    /// </summary>
    /// <param name="conditions">The conditions on the implementation row's fields.</param>
    /// <returns>The filter, or the failure that names the table and what it lacks.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<IFilterNode> ImplementationRows(IReadOnlyList<IFilterNode> conditions)
    {
        var containers = StoreContainers();
        if (!containers.HasSucceeded(out var declared) || declared is null)
            return containers.PassUp<IFilterNode>();

        var nodes = new List<IFilterNode>();
        foreach (var name in _implementations.Values.Select(provider => provider.ContainerName).Distinct(StringComparer.Ordinal))
        {
            var table = Resolved(name, [], declared);
            if (!table.HasSucceeded(out var tableValue) || tableValue is not { } resolved)
                return table.PassUp<IFilterNode>();

            nodes.Add(CurrentRows(resolved, conditions));
        }

        return nodes.Count == 0
            ? Failure.From(DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.NoImplementationProvider(_logger, typeof(TDomain).Name, LogPlaceholders.None))
            : Result<IFilterNode>.Succeeded(nodes.Count == 1 ? nodes[0] : new FilterGroup { Operator = LogicalOperator.Or, Nodes = nodes });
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IReadOnlyList<IDataContainer>> StoreContainers()
    {
        var gateway = _gatewayProvider.Get(DataStoreName);
        if (!gateway.HasSucceeded(out var store) || store is null)
            return gateway.PassUp<IReadOnlyList<IDataContainer>>();

        return Result<IReadOnlyList<IDataContainer>>.Succeeded(
        [
            .. store.DataStores
                .Where(dataStore => string.Equals(dataStore.Name, DataStoreName, StringComparison.Ordinal))
                .SelectMany(dataStore => dataStore.Paths)
                .SelectMany(path => path.Containers),
        ]);
    }

    // The conditions that find the searched text in the declared fields of each implementation table: a current row of that table, joined to the domain row.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IReadOnlyList<IFilterNode>> ImplementationSearchNodes(DomainSearch search)
    {
        var searches = ImplementationSearches();
        if (!searches.HasSucceeded(out var searchesValue) || searchesValue is not { } tables)
            return searches.PassUp<IReadOnlyList<IFilterNode>>();

        return Result<IReadOnlyList<IFilterNode>>.Succeeded(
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IReadOnlyList<ConfigurationImplementationSearch>> ImplementationSearches()
    {
        var declared = _implementations.Values.OfType<IImplementationListSearch>()
            .GroupBy(search => search.ContainerName, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();
        if (declared.Count == 0)
            return Result<IReadOnlyList<ConfigurationImplementationSearch>>.Succeeded([]);

        var containers = StoreContainers();
        if (!containers.HasSucceeded(out var stored) || stored is null)
            return containers.PassUp<IReadOnlyList<ConfigurationImplementationSearch>>();

        var tables = new List<ConfigurationImplementationSearch>();
        foreach (var search in declared)
        {
            var table = Resolved(search.ContainerName, search.SearchedFields, stored);
            if (!table.HasSucceeded(out var tableValue) || tableValue is not { } resolved)
                return table.PassUp<IReadOnlyList<ConfigurationImplementationSearch>>();
            tables.Add(resolved);
        }

        return Result<IReadOnlyList<ConfigurationImplementationSearch>>.Succeeded(tables);
    }

    // A related table is found by name in the store, so the name must be declared once; the join is the one key of that table that references the domain table.
    [ReturnsResultCodeRange(61085, 61086)]
    private Result<ConfigurationImplementationSearch> Resolved(string containerName, IReadOnlyList<string> fields, IReadOnlyList<IDataContainer> containers)
    {
        var named = containers.Where(container => string.Equals(container.Name, containerName, StringComparison.Ordinal)).ToList();
        if (named.Count != 1)
            return Failure.From(DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.ImplementationSearchContainerNotDeclared(
                _logger, typeof(TDomain).Name, containerName, DataStoreName, named.Count));

        var references = named[0].Keys
            .Where(key => key.ReferencedContainer is { } referenced
                && string.Equals(referenced.Name, _commands.TableName, StringComparison.Ordinal)
                && key.KeyFields.Count > 0
                && key.KeyFields.All(field => field.ReferencedField is not null))
            .ToList();
        if (references.Count != 1)
            return Failure.From(DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.ImplementationSearchKeyNotDeclared(
                _logger, typeof(TDomain).Name, containerName, _commands.TableName, references.Count));

        return Result<ConfigurationImplementationSearch>.Succeeded(new ConfigurationImplementationSearch(
            containerName,
            [.. references[0].KeyFields.Select(field => (field.ReferencedField!.Name, field.LocalField.Name))],
            fields));
    }

    private static FilterCondition Equal(string field, object value)
        => new() { PropertyName = field, Operator = FilterOperators.ByName("Equal"), Value = value };
}
