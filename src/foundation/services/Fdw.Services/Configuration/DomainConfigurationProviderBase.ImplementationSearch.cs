using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Configuration;

// The fields of an implementation table a list search finds a thing by (FDW-8168): each table a provider registered on this domain declares is found by name in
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

    // The conditions that find the searched text in the declared fields of each implementation table: a current row of that table, joined to the domain row.
    private IGenericResult<IReadOnlyList<IFilterNode>> ImplementationSearchNodes(DomainSearch search)
    {
        var searches = ImplementationSearches();
        if (searches.IsFailure || searches.Value is not { } tables)
            return searches.ToNewResult<IReadOnlyList<IFilterNode>>();

        return GenericResult<IReadOnlyList<IFilterNode>>.Success(
        [
            .. tables.Where(table => table.Fields.Count > 0).Select(table => new RelatedRowsFilter
            {
                TargetContainerName = table.Container,
                KeyConditions = table.KeyConditions,
                TargetFilter = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        Equal(CurrentField, true),
                        Equal(DeletedField, false),
                        new FilterGroup
                        {
                            Operator = LogicalOperator.Or,
                            Nodes = [.. table.Fields.Select(field => new FilterCondition { PropertyName = field, Operator = search.Match, Value = search.Text })],
                        },
                    ],
                },
            }),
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

        var gateway = _gatewayProvider.Get(DataStoreName);
        if (gateway.IsFailure || gateway.Value is not { } store)
            return gateway.ToNewResult<IReadOnlyList<ConfigurationImplementationSearch>>();

        var containers = store.DataStores
            .Where(dataStore => string.Equals(dataStore.Name, DataStoreName, StringComparison.Ordinal))
            .SelectMany(dataStore => dataStore.Paths)
            .SelectMany(path => path.Containers)
            .ToList();
        var tables = new List<ConfigurationImplementationSearch>();
        foreach (var search in declared)
        {
            var table = Resolved(search, containers);
            if (table.IsFailure || table.Value is not { } resolved)
                return table.ToNewResult<IReadOnlyList<ConfigurationImplementationSearch>>();
            tables.Add(resolved);
        }

        return GenericResult<IReadOnlyList<ConfigurationImplementationSearch>>.Success(tables);
    }

    // A related table is found by name in the store, so the name must be declared once; the join is the one key of that table that references the domain table.
    private IGenericResult<ConfigurationImplementationSearch> Resolved(IImplementationListSearch search, IReadOnlyList<IDataContainer> containers)
    {
        var named = containers.Where(container => string.Equals(container.Name, search.ContainerName, StringComparison.Ordinal)).ToList();
        if (named.Count != 1)
            return GenericResult<ConfigurationImplementationSearch>.Failure(DefaultConfigurationProviderLog.ImplementationSearchContainerNotDeclared(
                _logger, typeof(TDomain).Name, search.ContainerName, DataStoreName, named.Count));

        var references = named[0].Keys
            .Where(key => key.ReferencedContainer is { } referenced
                && string.Equals(referenced.Name, _commands.TableName, StringComparison.Ordinal)
                && key.KeyFields.Count > 0
                && key.KeyFields.All(field => field.ReferencedField is not null))
            .ToList();
        if (references.Count != 1)
            return GenericResult<ConfigurationImplementationSearch>.Failure(DefaultConfigurationProviderLog.ImplementationSearchKeyNotDeclared(
                _logger, typeof(TDomain).Name, search.ContainerName, _commands.TableName, references.Count));

        return GenericResult<ConfigurationImplementationSearch>.Success(new ConfigurationImplementationSearch(
            search.ContainerName,
            [.. references[0].KeyFields.Select(field => (field.ReferencedField!.Name, field.LocalField.Name))],
            search.SearchedFields));
    }

    private static FilterCondition Equal(string field, object value)
        => new() { PropertyName = field, Operator = FilterOperators.ByName("Equal"), Value = value };
}
