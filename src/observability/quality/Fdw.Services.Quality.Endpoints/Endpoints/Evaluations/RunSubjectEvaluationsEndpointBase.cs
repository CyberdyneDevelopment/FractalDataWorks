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

/// <summary>Runs every evaluation that checks a data set and is attached to it, and records each run (FDW-9867).</summary>
public abstract class RunSubjectEvaluationsEndpointBase : Endpoint<SubjectEvaluationsRequest, List<EvaluationRunResultResponse>>
{
    private readonly IQualityChecks _checks;
    private readonly IDataGatewayProvider _dataGateways;

    // Why resolved here rather than injected: the gateway is scoped and this is not, so holding one
    // would be a captive dependency. The provider is asked when a call is actually being made.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.Main);

    // The platform's own store, which a person's gateway is refused.
    private IDataGateway RunRecords => _dataGateways.ByName(DataGatewayNames.HostServices);

    /// <summary>Initializes a new instance of the <see cref="RunSubjectEvaluationsEndpointBase"/> class.</summary>
    protected RunSubjectEvaluationsEndpointBase(ILogger<RunSubjectEvaluationsEndpointBase> logger, IQualityChecks checks, IDataGatewayProvider dataGateways)
    {
        Logger = logger;
        _checks = checks;
        _dataGateways = dataGateways;
    }

    /// <summary>Gets the policy the route requires.</summary>
    protected virtual string ReadPolicy => "datasets:read";

    /// <summary>Gets the logger.</summary>
    protected new ILogger<RunSubjectEvaluationsEndpointBase> Logger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Post("/subjects/{Kind}/{SubjectId}/evaluations/run");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s =>
        {
            s.Summary = "Run a data set's evaluations";
            s.Description = "Kind is DataSet. Runs each evaluation attached to the data set that is turned on and whose type checks a data set, one answer and one recorded run each, and fires what their rules state.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(SubjectEvaluationsRequest req, CancellationToken ct)
    {
        if (!string.Equals(req.Kind, "DataSet", StringComparison.Ordinal))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(QualityCheckLog<RunSubjectEvaluationsEndpointBase>.KindNotRun(Logger, req.Kind)), HttpContext)).ConfigureAwait(false);
            return;
        }

        // Why the tenant is read first: a verdict is kept under the caller's active tenant, so a caller with none is refused before any row is read, not after
        // a check has run whose verdict could not be kept.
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

        IReadOnlyList<QualityCheckTarget> enabled = [.. targets.Where(target => target.Configuration.IsEnabled)];
        if (enabled.Count == 0)
        {
            await Send.OkAsync([], ct).ConfigureAwait(false);
            return;
        }

        // Why a failed read is the answer and not a 200 whose check "Failed" (FDW-1162): nothing ran. The read's own code decides the status, and a refusal's
        // reason reaches the caller through the mapper, written once.
        var rows = await EvaluationRunTarget.ReadRows(Gateway, enabled[0].DataSetName, Logger, ct).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is not { } data)
        {
            var (statusCode, problem) = ResultHttpStatusMapper.Map(rows, HttpContext);
            await Send.ResultAsync(TypedResults.Json(problem, statusCode: statusCode)).ConfigureAwait(false);
            return;
        }

        var ran = await EvaluationRuns.CheckAndRecord(
            _checks, RunRecords, Resolve<IHostPipelineRuns>().OperationalConnection, EvaluationRunTarget.Subject(enabled[0].DataSetId, enabled[0].DataSetName, tenantValue, data), enabled, Logger, ct).ConfigureAwait(false);
        if (!ran.HasSucceeded(out var ranValue) || ranValue is not { } answers)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(ran, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync([.. answers], ct).ConfigureAwait(false);
    }
}
