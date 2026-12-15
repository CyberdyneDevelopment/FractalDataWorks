using System;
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

// Turns a domain query's search into the filter that selects it (FDW-8143): a field the provider declares matches the text, or a field an implementation provider
// declares on its own table (FDW-8168), or a description of the thing, or of something it contains, says it. A search on a provider that declares nothing is refused, never answered as though no search were asked.
internal static class ConfigurationListSearching
{
    internal static async Task<IGenericResult<DomainQuery>> Searched(
        DomainQuery query, object provider, string domain, Func<DomainSearch, IGenericResult<IReadOnlyList<IFilterNode>>> implementationNodes, ILogger logger,
        CancellationToken cancellationToken)
    {
        if (query.Search is not { } search)
            return GenericResult<DomainQuery>.Success(query);

        if (provider is not IConfigurationFieldSearch declared)
            return GenericResult<DomainQuery>.Failure(DefaultConfigurationProviderLog.SearchNotDeclared(logger, domain));

        IReadOnlyList<IFilterNode> descriptionNodes = [];
        if (provider is IConfigurationListSearch withDescriptions)
        {
            var described = await withDescriptions.Descriptions.Matching(
                nameof(DomainConfiguration.Id), withDescriptions.DescriptionType, withDescriptions.ContainedDescriptionTypes, search, cancellationToken).ConfigureAwait(false);
            if (described.IsFailure || described.Value is not { } matched)
                return described.ToNewResult<DomainQuery>();
            descriptionNodes = matched;
        }

        // The fields an implementation provider declares on its own table are found in the same query (FDW-8168).
        var implemented = implementationNodes(search);
        if (implemented.IsFailure || implemented.Value is not { } implementationConditions)
            return implemented.ToNewResult<DomainQuery>();

        List<IFilterNode> any =
        [
            .. declared.SearchedFields.Select(field => new FilterCondition { PropertyName = field, Operator = search.Match, Value = search.Text }),
            .. implementationConditions,
            .. descriptionNodes,
        ];
        if (any.Count == 0)
            return GenericResult<DomainQuery>.Failure(DefaultConfigurationProviderLog.SearchNotDeclared(logger, domain));

        DefaultConfigurationProviderLog.DomainListSearched(logger, domain, declared.SearchedFields.Count, descriptionNodes.Count);
        var matching = any.Count == 1 ? any[0] : new FilterGroup { Operator = LogicalOperator.Or, Nodes = any };
        var filter = query.Filter?.Root is { } asked ? new FilterGroup { Operator = LogicalOperator.And, Nodes = [asked, matching] } : matching;
        return GenericResult<DomainQuery>.Success(new DomainQuery(
            new FilterExpression { Root = filter }, query.Ordering, query.Skip, query.Take, query.IncludeTotal, null));
    }
}
