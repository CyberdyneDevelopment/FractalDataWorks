using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Web.RestEndpoints.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

using Fdw.Services.Pipelines;
using Fdw.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Endpoint to get a specific pipeline execution record.
/// </summary>
public abstract class GetPipelineExecutionEndpointBase : Endpoint<GetPipelineExecutionRequest, PipelineExecutionRecord?>
{
    /// <summary>Initializes a new instance of the <see cref="GetPipelineExecutionEndpointBase"/> class.</summary>
        private readonly IDataGatewayProvider _dataGateways;

    /// <summary>Initializes a new instance of the <see cref="GetPipelineExecutionEndpointBase"/> class.</summary>
    protected GetPipelineExecutionEndpointBase(ILogger logger, IDataGatewayProvider dataGateways)
    {
        EndpointLogger = logger;
        _dataGateways = dataGateways;
    }


    /// <summary>Gets the data gateway.</summary>
    // Why resolved here rather than injected: the gateway is scoped and this is not, so holding one
    // would be a captive dependency. The provider is asked when a call is actually being made.
    protected IDataGateway DataGateway => _dataGateways.ByName(DataGatewayNames.Main);

    /// <summary>Gets the logger instance. Resolved during HandleAsync.</summary>
    protected ILogger EndpointLogger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/etl/history/{ExecutionId}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("pipelines:read");
#endif
        Summary(s =>
        {
            s.Summary = "Get pipeline execution details";
            s.Description = "Returns detailed information about a specific pipeline execution by its execution ID.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(GetPipelineExecutionRequest req, CancellationToken ct)
    {
        
        // Fails here as well as in the Registration phase: registration proves it for a real host,
        // and this proves it for anything that reaches the endpoint without having run registration.
        if (string.IsNullOrWhiteSpace(PipelineServiceTypes.OperationalConnection))
        {
            await Send.ResultAsync(TypedResults.Json(new
                {
                    Error = "The Pipelines operational connection is not configured",
                    Details = "The host must set PipelineServiceTypes.OperationalConnection before this endpoint can read execution history."
                }, statusCode: 500)).ConfigureAwait(false);
            return;
        }

        OnFetchingExecutionRecord(req.ExecutionId);

        var reach = await PipelineExecutionHistory.ReachOf(HttpContext.RequestServices, EndpointLogger, ct).ConfigureAwait(false);
        if (reach.IsFailure || reach.Value is not { } scope)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(reach, HttpContext)).ConfigureAwait(false);
            return;
        }

        // A run of a tenant the caller does not reach answers as a run that does not exist.
        var result = await PipelineExecutionHistory.ById(DataGateway, EndpointLogger, scope, req.ExecutionId, ct).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            OnExecutionHistoryFetchFailed(result.FailureReason().Message);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        var dbRecord = result.Value;
        if (dbRecord == null)
        {
            OnExecutionRecordNotFound(req.ExecutionId);
            await HttpContext.WriteNotFound("PipelineExecution", req.ExecutionId.ToString(), ct).ConfigureAwait(false);
            return;
        }

        var record = MapToExecutionRecord(dbRecord);

        await Send.OkAsync(record, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Maps a database record to an execution record DTO.
    /// </summary>
    protected virtual PipelineExecutionRecord MapToExecutionRecord(PipelineExecutionDbRecord dbRecord) => PipelineExecutionRecordMapping.From(dbRecord);

    /// <summary>Called when fetching execution record. Override for custom logging.</summary>
    protected virtual void OnFetchingExecutionRecord(Guid executionId) { }

    /// <summary>Called when execution history fetch fails. Override for custom logging.</summary>
    protected virtual void OnExecutionHistoryFetchFailed(string error) { }

    /// <summary>Called when execution record is not found. Override for custom logging.</summary>
    protected virtual void OnExecutionRecordNotFound(Guid executionId) { }
}
