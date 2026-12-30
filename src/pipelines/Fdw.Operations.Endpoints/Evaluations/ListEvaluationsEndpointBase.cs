using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.Logging;
using System.Linq;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// Lists the evaluations, one page at a time (FDW-3948): each with its type, the kind of subject it judges, whether it is judged and how many rules it has.
/// <c>?q=</c> finds an evaluation by its name and its description, in the one query that reads the page and each evaluation's description (FDW-8146).
/// </summary>
public abstract class ListEvaluationsEndpointBase : CrudPageEndpointBase<IEvaluationImplementationConfiguration, EvaluationSummaryResponse>
{
    private readonly IEvaluationConfigurationProvider _evaluations;

    /// <summary>Initializes a new instance of the <see cref="ListEvaluationsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluations">The evaluations.</param>
    protected ListEvaluationsEndpointBase(ILogger<ListEvaluationsEndpointBase> logger, IEvaluationConfigurationProvider evaluations)
        : base(logger)
    {
        _evaluations = evaluations;
    }

    /// <inheritdoc />
    protected override string ResourceName => "evaluations";

    /// <summary>Gets the policy the route requires: any type's read permission; the list then keeps the types the caller may read.</summary>
    protected override string ReadPolicy => EvaluationPermissions.AnyOf(EvaluationTypes.All().Values, EvaluationPermissions.Read);

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of evaluations in name order, sized by ?skip= and ?take=. ?q= finds text in the name and in the description, as ?match= says and as far as " +
        "the DescriptionSearchReach setting reaches; ?id= keeps those ids; ?total=true adds how many evaluations the selections keep in all. hasMore says whether " +
        "another page follows. ?type= keeps the evaluations of the types it states, and may repeat. The list holds only the types the caller may read; stating another is refused.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConfigurationPage<IEvaluationImplementationConfiguration>>> LoadPage(PaginatedListRequest paging, CancellationToken ct)
    {
        var readable = await EvaluationAccess.TypesHeld(HttpContext, EvaluationTypes.All().Values, EvaluationPermissions.Read, Logger).ConfigureAwait(false);
        var stated = new List<object?>();
        foreach (var type in HttpContext.Request.Query["type"])
        {
            if (type is null || ReferenceEquals(EvaluationTypes.ByName(type), EvaluationTypes.NotFound))
            {
                return EvaluationRefusal.Of<ConfigurationPage<IEvaluationImplementationConfiguration>>("the list", $"'{type}' is not an evaluation type", Logger);
            }

            var allowed = await EvaluationAccess.Require(HttpContext, type, EvaluationPermissions.Read, Logger).ConfigureAwait(false);
            if (!allowed.IsSuccess)
            {
                return allowed.PassUp<ConfigurationPage<IEvaluationImplementationConfiguration>>();
            }

            stated.Add(EvaluationTypes.ByName(type).Name);
        }

        IFilterNode ofTypes = new FilterCondition
        {
            PropertyName = nameof(DomainConfiguration.Implementation),
            Operator = FilterOperators.ByName("In"),
            Value = stated.Count > 0 ? stated : [.. readable.Order(StringComparer.Ordinal)],
        };
        var filter = Search.IdFilter(nameof(DomainConfiguration.Id));
        return await _evaluations.Get(
            new DomainQuery(
                new FilterExpression { Root = filter?.Root is { } ids ? new FilterGroup { Operator = LogicalOperator.And, Nodes = [ids, ofTypes] } : ofTypes },
                null, paging.Skip, paging.Take, Search.IncludeTotal, Search.Search),
            ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.Whole, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<EvaluationSummaryResponse>> ToSummary(IEvaluationImplementationConfiguration item, CancellationToken ct) =>
        Task.FromResult(Result<EvaluationSummaryResponse>.Succeeded(EvaluationMapper.ToSummary(item)));
}
