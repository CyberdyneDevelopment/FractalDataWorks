using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Data.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

using Fdw.Services.Pipelines;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Endpoint to get pipeline execution history for a specific pipeline.
/// </summary>
public abstract class GetPipelineHistoryEndpointBase : Endpoint<GetPipelineStatusRequest, List<PipelineExecutionRecord>>
{
    private const int LatestRunCount = 100;

    private readonly IDataGatewayProvider _dataGateways;

    /// <summary>Initializes a new instance of the <see cref="GetPipelineHistoryEndpointBase"/> class.</summary>
    protected GetPipelineHistoryEndpointBase(ILogger<GetPipelineHistoryEndpointBase> logger, IDataGatewayProvider dataGateways)
    {
        EndpointLogger = logger;
        _dataGateways = dataGateways;
    }


    /// <summary>Gets the data gateway.</summary>
    // Why resolved here rather than injected: the gateway is scoped and this is not, so holding one
    // would be a captive dependency. The provider is asked when a call is actually being made.
    private IDataGateway DataGateway => _dataGateways.ByName(DataGatewayNames.HostServices);

    /// <summary>Gets the logger instance. Resolved during HandleAsync.</summary>
    protected ILogger<GetPipelineHistoryEndpointBase> EndpointLogger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/etl/pipelines/{Name}/history");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("pipelines:read");
#endif
        Summary(s =>
        {
            s.Summary = "Get execution history for a pipeline";
            s.Description = "Returns the latest 100 runs of a specific pipeline, newest first, each with its stored status beside success.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(GetPipelineStatusRequest req, CancellationToken ct)
    {
        OnFetchingExecutionHistory(req.Name);

        var reach = await PipelineExecutionHistory.ReachOf(HttpContext.RequestServices, EndpointLogger, ct).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue) || reachValue is not { } scope)
        {
            var (reachStatus, reachResponse) = ResultHttpStatusMapper.Map(reach, HttpContext);
            await Send.ResultAsync(TypedResults.Json(reachResponse, statusCode: reachStatus)).ConfigureAwait(false);
            return;
        }

        var rows = await PipelineExecutionHistory.Page(
            DataGateway,
            Resolve<IHostPipelineRuns>(),
            EndpointLogger,
            scope,
            new FilterExpression
            {
                Root = new FilterCondition
                {
                    PropertyName = "PipelineName",
                    Operator = FilterOperators.ByName("Equal"),
                    Value = req.Name
                }
            },
            0,
            LatestRunCount,
            ct).ConfigureAwait(false);

        if (!rows.HasSucceeded(out var rowsValue))
        {
            OnExecutionHistoryFetchFailed(rows.CurrentMessage);
            var (statusCode, errorResponse) = ResultHttpStatusMapper.Map(rows, HttpContext);
            await Send.ResultAsync(TypedResults.Json(errorResponse, statusCode: statusCode)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(rowsValue!.Select(MapToExecutionRecord).ToList(), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Maps a database record to an execution record DTO.
    /// </summary>
    protected virtual PipelineExecutionRecord MapToExecutionRecord(PipelineExecutionDbRecord dbRecord) => PipelineExecutionRecordMapping.From(dbRecord);

    /// <summary>Called when fetching execution history. Override for custom logging.</summary>
    protected virtual void OnFetchingExecutionHistory(string pipelineName) { }

    /// <summary>Called when execution history fetch fails. Override for custom logging.</summary>
    protected virtual void OnExecutionHistoryFetchFailed(string? error) { }
}
