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
using Fdw.Services.Quality.Checks;
using Fdw.Services.Quality.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Quality.Endpoints;

/// <summary>The latest recorded run of each evaluation that checks a data set (FDW-9867).</summary>
public abstract class ListLatestSubjectEvaluationRunsEndpointBase : Endpoint<SubjectEvaluationsRequest, List<EvaluationRunResponse>>
{
    private readonly IQualityChecks _checks;
    private readonly IDataGatewayProvider _dataGateways;

    // Why resolved here rather than injected: the gateway is scoped and this is not, so holding one
    // would be a captive dependency. The provider is asked when a call is actually being made.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.HostServices);

    /// <summary>Initializes a new instance of the <see cref="ListLatestSubjectEvaluationRunsEndpointBase"/> class.</summary>
    protected ListLatestSubjectEvaluationRunsEndpointBase(ILogger<ListLatestSubjectEvaluationRunsEndpointBase> logger, IQualityChecks checks, IDataGatewayProvider dataGateways)
    {
        Logger = logger;
        _checks = checks;
        _dataGateways = dataGateways;
    }

    /// <summary>Gets the policy the route requires.</summary>
    protected virtual string ReadPolicy => "datasets:read";

    /// <summary>Gets the logger.</summary>
    protected new ILogger<ListLatestSubjectEvaluationRunsEndpointBase> Logger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/subjects/{Kind}/{SubjectId}/evaluations/runs/latest");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s =>
        {
            s.Summary = "The latest recorded run of each of a data set's evaluations";
            s.Description = "Kind is DataSet. One row per evaluation that has run on the data set. One that has never run has no row.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(SubjectEvaluationsRequest req, CancellationToken ct)
    {
        if (!string.Equals(req.Kind, "DataSet", StringComparison.Ordinal))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(QualityCheckLog<ListLatestSubjectEvaluationRunsEndpointBase>.KindNotRun(Logger, req.Kind)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var tenant = EvaluationRuns.CallerTenant(User, Logger);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(tenant, HttpContext)).ConfigureAwait(false);
            return;
        }

        var read = await _checks.OnDataSet(req.SubjectId, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } targets)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(read, HttpContext)).ConfigureAwait(false);
            return;
        }

        // Why one small read per evaluation and not the newest N rows of the data set reduced in memory: one last run before those N rows would be missing
        // from the answer and read as "never checked", which it is not.
        var latest = new List<EvaluationRunResponse>();
        foreach (var target in targets)
        {
            var runs = await EvaluationRuns.ForEvaluation(
                Gateway, Resolve<IHostPipelineRuns>().OperationalConnection, tenantValue, target.Configuration.Id, target.DataSetName, 1, Logger, ct).ConfigureAwait(false);
            if (!runs.HasSucceeded(out var runsValue) || runsValue is not { } rows)
            {
                var (statusCode, problem) = ResultHttpStatusMapper.Map(runs, HttpContext);
                await Send.ResultAsync(TypedResults.Json(problem, statusCode: statusCode)).ConfigureAwait(false);
                return;
            }

            latest.AddRange(rows.Select(EvaluationRuns.ToResponse));
        }

        await Send.OkAsync(latest, ct).ConfigureAwait(false);
    }
}
