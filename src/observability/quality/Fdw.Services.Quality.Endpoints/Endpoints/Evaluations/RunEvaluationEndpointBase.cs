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

/// <summary>Runs one evaluation now, on each data set it is attached to, and records each run (FDW-9867).</summary>
public abstract class RunEvaluationEndpointBase : Endpoint<EvaluationIdRequest, List<EvaluationRunResultResponse>>
{
    private readonly IQualityChecks _checks;
    private readonly IDataGatewayProvider _dataGateways;

    // Why resolved here rather than injected: the gateway is scoped and this is not, so holding one
    // would be a captive dependency. The provider is asked when a call is actually being made.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.Main);

    // The platform's own store, which a person's gateway is refused.
    private IDataGateway RunRecords => _dataGateways.ByName(DataGatewayNames.HostServices);

    /// <summary>Initializes a new instance of the <see cref="RunEvaluationEndpointBase"/> class.</summary>
    protected RunEvaluationEndpointBase(ILogger<RunEvaluationEndpointBase> logger, IQualityChecks checks, IDataGatewayProvider dataGateways)
    {
        Logger = logger;
        _checks = checks;
        _dataGateways = dataGateways;
    }

    /// <summary>Gets the policy the route requires.</summary>
    protected virtual string ReadPolicy => "datasets:read";

    /// <summary>Gets the logger.</summary>
    protected new ILogger<RunEvaluationEndpointBase> Logger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Post("/evaluations/{Id}/run");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ReadPolicy);
#endif
        Summary(s =>
        {
            s.Summary = "Run an evaluation";
            s.Description = "Runs an evaluation whose type checks a data set on each data set it is attached to, one answer and one recorded run each, and fires what its rules state. One attached to no data set is refused; one turned off answers Skipped and records nothing. A data set that cannot be read is the answer, and the runs recorded before it stay.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(EvaluationIdRequest req, CancellationToken ct)
    {
        // Why the tenant is read first: a verdict is kept under the caller's active tenant, so a caller with none is refused before any row is read, not after
        // a check has run whose verdict could not be kept.
        var tenant = EvaluationRuns.CallerTenant(User, Logger);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(tenant, HttpContext)).ConfigureAwait(false);
            return;
        }

        var read = await _checks.OfEvaluation(req.Id, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } targets)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(read, HttpContext)).ConfigureAwait(false);
            return;
        }

        var answers = new List<EvaluationRunResultResponse>();
        foreach (var target in targets)
        {
            if (!target.Configuration.IsEnabled)
            {
                answers.Add(new EvaluationRunResultResponse
                {
                    EvaluationId = req.Id,
                    DataSetName = target.DataSetName,
                    Status = QualityCheckOutcomes.ByName("Skipped").Name,
                    ExecutedAt = DateTime.UtcNow,
                    ErrorMessage = "The evaluation is turned off",
                });
                continue;
            }

            // Why a failed read is the answer and not a 200 whose check "Failed" (FDW-1162): nothing ran. The read's own code decides the status, and a refusal's
            // reason reaches the caller through the mapper, written once.
            var rows = await EvaluationRunTarget.ReadRows(Gateway, target.DataSetName, Logger, ct).ConfigureAwait(false);
            if (!rows.HasSucceeded(out var rowsValue) || rowsValue is not { } data)
            {
                var (statusCode, problem) = ResultHttpStatusMapper.Map(rows, HttpContext);
                await Send.ResultAsync(TypedResults.Json(problem, statusCode: statusCode)).ConfigureAwait(false);
                return;
            }

            var ran = await EvaluationRuns.CheckAndRecord(
                _checks, RunRecords, Resolve<IHostPipelineRuns>().OperationalConnection, EvaluationRunTarget.Subject(target.DataSetId, target.DataSetName, tenantValue, data), [target], Logger, ct).ConfigureAwait(false);
            if (!ran.HasSucceeded(out var ranValue) || ranValue is not { } recorded)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(ran, HttpContext)).ConfigureAwait(false);
                return;
            }

            answers.AddRange(recorded);
        }

        await Send.OkAsync(answers, ct).ConfigureAwait(false);
    }
}
