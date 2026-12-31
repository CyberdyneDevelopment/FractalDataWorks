using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<DomainQuery>> Resolved<TOwner>(DomainQuery query, object provider, string domain, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        if (query.Filter?.Root is not { } root || !Holds(root))
            return Result<DomainQuery>.Succeeded(query);

        if (provider is not IConfigurationListSearch declared)
            return Failure.From(DefaultConfigurationProviderLog<TOwner>.DescriptionFilterNotDeclared(logger, domain));

        var replaced = await Replaced(root, declared, cancellationToken).ConfigureAwait(false);
        if (!replaced.HasSucceeded(out var replacedValue) || replacedValue is not { } filter)
            return replaced.PassUp<DomainQuery>();

        DefaultConfigurationProviderLog<TOwner>.DescriptionFiltered(logger, domain, declared.DescriptionType);
        return Result<DomainQuery>.Succeeded(new DomainQuery(
            new FilterExpression { Root = filter }, query.Ordering, query.Skip, query.Take, query.IncludeTotal, query.Search));
    }

    private static bool Holds(IFilterNode node) => node switch
    {
        OwnDescriptionFilter => true,
        FilterGroup group => group.Nodes.Any(Holds),
        _ => false,
    };

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IFilterNode>> Replaced(IFilterNode node, IConfigurationListSearch declared, CancellationToken cancellationToken)
    {
        if (node is OwnDescriptionFilter described)
            return await declared.Descriptions.Describing(nameof(DomainConfiguration.Id), declared.DescriptionType, described.Search, cancellationToken).ConfigureAwait(false);
        if (node is not FilterGroup group)
            return Result<IFilterNode>.Succeeded(node);

        var children = new List<IFilterNode>(group.Nodes.Count);
        foreach (var child in group.Nodes)
        {
            var replaced = await Replaced(child, declared, cancellationToken).ConfigureAwait(false);
            if (!replaced.HasSucceeded(out var replacedValue) || replacedValue is not { } kept)
                return replaced;
            children.Add(kept);
        }

        return Result<IFilterNode>.Succeeded(new FilterGroup { Operator = group.Operator, Nodes = children });
    }
}
