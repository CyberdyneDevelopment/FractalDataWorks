using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.Logging;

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

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of evaluations in name order, sized by ?skip= and ?take=. ?q= finds text in the name and in the description, as ?match= says and as far as " +
        "the DescriptionSearchReach setting reaches; ?id= keeps those ids; ?total=true adds how many evaluations the selections keep in all. hasMore says whether " +
        "another page follows.";

    /// <inheritdoc />
    protected override Task<IGenericResult<ConfigurationPage<IEvaluationImplementationConfiguration>>> LoadPage(PaginatedListRequest paging, CancellationToken ct) =>
        _evaluations.Get(
            new DomainQuery(Search.IdFilter(nameof(DomainConfiguration.Id)), null, paging.Skip, paging.Take, Search.IncludeTotal, Search.Search),
            ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.Whole, ct);

    /// <inheritdoc />
    protected override Task<IGenericResult<EvaluationSummaryResponse>> ToSummary(IEvaluationImplementationConfiguration item, CancellationToken ct) =>
        Task.FromResult(GenericResult<EvaluationSummaryResponse>.Success(EvaluationMapper.ToSummary(item)));
}
