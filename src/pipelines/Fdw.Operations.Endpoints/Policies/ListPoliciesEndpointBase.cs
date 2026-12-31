using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Clients.Models;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>
/// Streams one page of policies (FDW-9493). <c>?forEvaluationType=</c> keeps the policies whose type can act on what that evaluation type judges, the ones a rule of it may
/// fire; an evaluation type that does not exist is refused before anything is read.
/// </summary>
public abstract class ListPoliciesEndpointBase : CrudPageEndpointBase<IPolicyImplementationConfiguration, PolicyPayload>
{
    private const string ForEvaluationType = "forEvaluationType";

    private readonly IPolicyConfigurationProvider _policies;
    private IEvaluationType? _evaluationType;

    /// <summary>Initializes a new instance of the <see cref="ListPoliciesEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="policies">The policies.</param>
    protected ListPoliciesEndpointBase(ILogger<ListPoliciesEndpointBase> logger, IPolicyConfigurationProvider policies)
        : base(logger)
    {
        _policies = policies;
    }

    /// <inheritdoc />
    protected override string ResourceName => "policies";

    /// <inheritdoc />
    protected override string ReadPolicy => "evaluations:read";

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of policies in name order, sized by ?skip= and ?take=. ?forEvaluationType= keeps those a rule of that evaluation type may fire. ?q= finds text in the " +
        "name and in the description, as ?match= says; ?id= keeps those ids; ?total=true adds how many the selections keep in all. hasMore says whether another page follows.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<ConfigurationPage<IPolicyImplementationConfiguration>>> LoadPage(PaginatedListRequest paging, CancellationToken ct)
    {
        if (HttpContext.Request.Query.TryGetValue(ForEvaluationType, out var stated) && stated.ToString() is { Length: > 0 } evaluationType)
        {
            var type = EvaluationTypes.ByName(evaluationType);
            if (ReferenceEquals(type, EvaluationTypes.NotFound))
            {
                return Task.FromResult<Result<ConfigurationPage<IPolicyImplementationConfiguration>>>(Failure.From(
                    OperationsResultCodes.ByName("EvaluationTypeUnknown"), Logger, ResultDetails.Create().With("EvaluationType", evaluationType)));
            }

            _evaluationType = type;
        }

        return _policies.Get(
            new DomainQuery(Search.IdFilter(nameof(DomainConfiguration.Id)), null, paging.Skip, paging.Take, Search.IncludeTotal, Search.Search),
            ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.Whole, ct);
    }

    /// <inheritdoc />
    protected override ValueTask<bool> Include(IPolicyImplementationConfiguration item, CancellationToken ct)
    {
        // Why a policy of a type this host does not register is left out of a narrowed list: no rule can fire it here, and the sentinel declares nothing it acts on.
        var type = PolicyTypes.ByName(item.Implementation);
        return ValueTask.FromResult(_evaluationType is not { } judging || (!ReferenceEquals(type, PolicyTypes.NotFound) && type.ActsOn.Any(judging.JudgesSubject)));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<PolicyPayload>> ToSummary(IPolicyImplementationConfiguration item, CancellationToken ct) =>
        Task.FromResult(Result<PolicyPayload>.Succeeded(PolicyMapper.ToPayload(item)));
}
