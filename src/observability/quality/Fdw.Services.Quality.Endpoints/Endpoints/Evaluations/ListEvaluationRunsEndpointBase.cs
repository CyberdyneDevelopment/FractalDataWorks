using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.Abstractions;
using Fdw.Operations.Endpoints.Evaluations;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Quality;
using Fdw.Services.Quality.Checks;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Quality.Endpoints;

/// <summary>The recorded runs of an evaluation, newest first (FDW-9867).</summary>
public abstract class ListEvaluationRunsEndpointBase : Endpoint<EvaluationRunsRequest, List<EvaluationRunResponse>>
{
    private readonly IDataGatewayProvider _dataGateways;

    // Why resolved here rather than injected: the gateway is scoped and this is not, so holding one
    // would be a captive dependency. The provider is asked when a call is actually being made.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.HostServices);

    /// <summary>Initializes a new instance of the <see cref="ListEvaluationRunsEndpointBase"/> class.</summary>
    protected ListEvaluationRunsEndpointBase(ILogger<ListEvaluationRunsEndpointBase> logger, IDataGatewayProvider dataGateways)
    {
        Logger = logger;
        _dataGateways = dataGateways;
    }

    /// <summary>Gets the policy the route requires.</summary>
    protected virtual string ReadPolicy => "datasets:read";

    /// <summary>Gets the logger.</summary>
    protected new ILogger<ListEvaluationRunsEndpointBase> Logger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/evaluations/{Id}/runs");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s =>
        {
            s.Summary = "List the recorded runs of an evaluation";
            s.Description = "The newest runs first, on every data set it has run on; each row says which. Take is required: at least 1, and at most the MaxPaginationSize setting for the caller's tenant and role (ApiKeyMaxPaginationSize for an API key); a larger take is refused, never cut short. The runs of a deleted evaluation are still read.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(EvaluationRunsRequest req, CancellationToken ct)
    {
        if (req.Take < 1)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(QualityCheckEndpointLog<ListEvaluationRunsEndpointBase>.TakeNotPositive(Logger, req.Take)), HttpContext)).ConfigureAwait(false);
            return;
        }

        // The largest page is the paging settings' every list is held to (FDW-7106); a take they would cut is refused, never cut short.
        var page = await PaginationQuery.Resolve(HttpContext, Logger, 0, req.Take, ct).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(page, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (pageValue!.Take < req.Take)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(QualityCheckEndpointLog<ListEvaluationRunsEndpointBase>.TakeOutOfRange(Logger, pageValue.Take, req.Take)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var tenant = EvaluationRuns.CallerTenant(User, Logger);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(tenant, HttpContext)).ConfigureAwait(false);
            return;
        }

        var read = await EvaluationRuns.ForEvaluation(
            Gateway, Resolve<IHostPipelineRuns>().OperationalConnection, tenantValue, req.Id, null, req.Take, Logger, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } rows)
        {
            var (statusCode, problem) = ResultHttpStatusMapper.Map(read, HttpContext);
            await Send.ResultAsync(TypedResults.Json(problem, statusCode: statusCode)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(rows.Select(EvaluationRuns.ToResponse).ToList(), ct).ConfigureAwait(false);
    }
}
