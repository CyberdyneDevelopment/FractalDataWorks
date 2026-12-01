using System.Collections.Generic;
using System.Linq;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Configuration;

// Replaces each condition on a record's own description in a domain query's filter (FDW-8148) with the condition the descriptions service writes over the
// description table, so the page is read in one query. A provider that declares no description refuses the query; it is never answered as though the
// condition were not there.
internal static class ConfigurationDescribedFiltering
{
    internal static IGenericResult<DomainQuery> Resolved(DomainQuery query, object provider, string domain, ILogger logger)
    {
        if (query.Filter?.Root is not { } root || !Holds(root))
            return GenericResult<DomainQuery>.Success(query);

        if (provider is not IConfigurationListSearch declared)
            return GenericResult<DomainQuery>.Failure(DefaultConfigurationProviderLog.DescriptionFilterNotDeclared(logger, domain));

        var replaced = Replaced(root, declared);
        if (replaced.IsFailure || replaced.Value is not { } filter)
            return replaced.ToNewResult<DomainQuery>();

        DefaultConfigurationProviderLog.DescriptionFiltered(logger, domain, declared.DescriptionType);
        return GenericResult<DomainQuery>.Success(new DomainQuery(
            new FilterExpression { Root = filter }, query.Ordering, query.Skip, query.Take, query.IncludeTotal, query.Search));
    }

    private static bool Holds(IFilterNode node) => node switch
    {
        OwnDescriptionFilter => true,
        FilterGroup group => group.Nodes.Any(Holds),
        _ => false,
    };

    private static IGenericResult<IFilterNode> Replaced(IFilterNode node, IConfigurationListSearch declared)
    {
        if (node is OwnDescriptionFilter described)
            return declared.Descriptions.Describing(nameof(DomainConfiguration.Id), declared.DescriptionType, described.Search);
        if (node is not FilterGroup group)
            return GenericResult<IFilterNode>.Success(node);

        var children = new List<IFilterNode>(group.Nodes.Count);
        foreach (var child in group.Nodes)
        {
            var replaced = Replaced(child, declared);
            if (replaced.IsFailure || replaced.Value is not { } kept)
                return replaced;
            children.Add(kept);
        }

        return GenericResult<IFilterNode>.Success(new FilterGroup { Operator = group.Operator, Nodes = children });
    }
}
