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
using Fdw.Services.Quality.Abstractions.TypeCollections.QualityCheckOutcomeOptions;
using Fdw.Services.Quality.Checks;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Quality.Endpoints;

/// <summary>How the checks of data sets stand, by their latest recorded runs (FDW-9867).</summary>
public abstract class GetEvaluationRunCountsEndpointBase : EndpointWithoutRequest<EvaluationRunCountsResponse>
{
    private readonly IQualityChecks _checks;
    private readonly IDataGatewayProvider _dataGateways;

    // Why resolved here rather than injected: the gateway is scoped and this is not, so holding one
    // would be a captive dependency. The provider is asked when a call is actually being made.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.HostServices);

    /// <summary>Initializes a new instance of the <see cref="GetEvaluationRunCountsEndpointBase"/> class.</summary>
    protected GetEvaluationRunCountsEndpointBase(ILogger<GetEvaluationRunCountsEndpointBase> logger, IQualityChecks checks, IDataGatewayProvider dataGateways)
    {
        Logger = logger;
        _checks = checks;
        _dataGateways = dataGateways;
    }

    /// <summary>Gets the policy the route requires.</summary>
    protected virtual string ReadPolicy => "datasets:read";

    /// <summary>Gets the logger.</summary>
    protected new ILogger<GetEvaluationRunCountsEndpointBase> Logger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/evaluations/run-counts");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s =>
        {
            s.Summary = "How many checks of data sets pass and fail";
            s.Description = "Counts each evaluation that checks a data set once for each data set it is attached to, and how many of those passed and failed their latest recorded run. One never run, or whose latest run did not judge the rows, is in the total only. One attached to no data set is not counted.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(CancellationToken ct)
    {
        var tenant = EvaluationRuns.CallerTenant(User, Logger);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(tenant, HttpContext)).ConfigureAwait(false);
            return;
        }

        var read = await _checks.Every(ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } targets)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(read, HttpContext)).ConfigureAwait(false);
            return;
        }

        var outcomes = new List<string>();
        foreach (var target in targets)
        {
            var runs = await EvaluationRuns.ForEvaluation(
                Gateway, Resolve<IHostPipelineRuns>().OperationalConnection, tenantValue, target.Configuration.Id, target.DataSetName, 1, Logger, ct).ConfigureAwait(false);
            if (!runs.HasSucceeded(out var runsValue) || runsValue is not { } rows)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(runs, HttpContext)).ConfigureAwait(false);
                return;
            }

            outcomes.AddRange(rows.Select(row => row.Outcome));
        }

        await Send.OkAsync(new EvaluationRunCountsResponse
        {
            Total = targets.Count,
            Passing = outcomes.FindAll(outcome => string.Equals(outcome, QualityCheckOutcomes.ByName("Passed").Name, StringComparison.Ordinal)).Count,
            Failing = outcomes.FindAll(outcome => string.Equals(outcome, QualityCheckOutcomes.ByName("Failed").Name, StringComparison.Ordinal)).Count,
        }, ct).ConfigureAwait(false);
    }
}
