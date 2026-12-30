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
using Fdw.Web.Endpoints.Contracts;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Endpoints.Logging;
using Fdw.Results;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Endpoint to list pipeline execution history.
/// </summary>
public abstract class ListPipelineHistoryEndpointBase : Endpoint<ListPipelineHistoryRequest, PaginatedResponse<PipelineExecutionRecord>>
{
    /// <summary>Initializes a new instance of the <see cref="ListPipelineHistoryEndpointBase"/> class.</summary>
        private readonly IDataGatewayProvider _dataGateways;

    /// <summary>Initializes a new instance of the <see cref="ListPipelineHistoryEndpointBase"/> class.</summary>
    protected ListPipelineHistoryEndpointBase(ILogger<ListPipelineHistoryEndpointBase> logger, IDataGatewayProvider dataGateways)
    {
        EndpointLogger = logger;
        _dataGateways = dataGateways;
    }


    /// <summary>Gets the data gateway.</summary>
    // Why resolved here rather than injected: the gateway is scoped and this is not, so holding one
    // would be a captive dependency. The provider is asked when a call is actually being made.
    private IDataGateway DataGateway => _dataGateways.ByName(DataGatewayNames.HostServices);

    /// <summary>Gets the logger instance. Resolved during HandleAsync.</summary>
    protected ILogger<ListPipelineHistoryEndpointBase> EndpointLogger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/etl/history");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("pipelines:read");
#endif
        Summary(s =>
        {
            s.Summary = "List pipeline execution history";
            s.Description = "Returns a paginated list of pipeline execution history, newest first, with optional filtering by pipeline name and either success (false means the stored status Failed) or status (the stored status of the run: Running, Succeeded, Failed). Each run answers its stored status beside success.";
            s.ExampleRequest = new ListPipelineHistoryRequest { Page = 1, PageSize = 25, PipelineName = "NflDataSync" };
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(ListPipelineHistoryRequest req, CancellationToken ct)
    {
        var paging = await PaginationQuery.ResolvePage(HttpContext, EndpointLogger, req.Page, req.PageSize, ct).ConfigureAwait(false);
        if (!paging.HasSucceeded(out var pagingValue))
        {
            await Refuse(paging.PassUp(), ct).ConfigureAwait(false);
            return;
        }

        var page = pagingValue!;

        if (req.Success is { } successAsked && !string.IsNullOrWhiteSpace(req.Status))
        {
            await Refuse(Failure.From(PipelineEndpointLog<ListPipelineHistoryEndpointBase>.HistorySuccessAndStatusBothGiven(EndpointLogger, successAsked, req.Status)), ct).ConfigureAwait(false);
            return;
        }
        OnFetchingExecutionHistory(req.PipelineName);

        var reach = await PipelineExecutionHistory.ReachOf(HttpContext.RequestServices, EndpointLogger, ct).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue) || reachValue is not { } scope)
        {
            await Refuse(reach.PassUp(), ct).ConfigureAwait(false);
            return;
        }

        var filter = HistoryFilter(req);

        var rows = await PipelineExecutionHistory.Page(DataGateway, Resolve<IHostPipelineRuns>(), EndpointLogger, scope, filter, page.Skip, page.Take, ct).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue))
        {
            OnExecutionHistoryFetchFailed(rows.CurrentMessage);
            await Refuse(rows.PassUp(), ct).ConfigureAwait(false);
            return;
        }

        var total = await PipelineExecutionHistory.Count(DataGateway, Resolve<IHostPipelineRuns>(), EndpointLogger, scope, filter, ct).ConfigureAwait(false);
        if (!total.HasSucceeded(out var totalValue))
        {
            OnExecutionHistoryFetchFailed(total.CurrentMessage);
            await Refuse(total.PassUp(), ct).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(new PaginatedResponse<PipelineExecutionRecord>
        {
            Items = rowsValue!.Select(MapToExecutionRecord).ToList(),
            Page = req.Page,
            PageSize = page.Take,
            TotalCount = totalValue
        }, ct).ConfigureAwait(false);
    }

    // Success is the stored status Succeeded (true) or Failed (false); Status is the stored status as given.
    // The request is refused before this when both are given, so at most one of the two adds a condition.
    private static FilterExpression? HistoryFilter(ListPipelineHistoryRequest req)
    {
        var conditions = new List<IFilterNode>();

        if (!string.IsNullOrWhiteSpace(req.PipelineName))
        {
            conditions.Add(Equal("PipelineName", req.PipelineName));
        }

        if (req.Success is { } success)
        {
            conditions.Add(Equal("Status", success ? "Succeeded" : "Failed"));
        }

        if (!string.IsNullOrWhiteSpace(req.Status))
        {
            conditions.Add(Equal("Status", req.Status));
        }

        return FilterGroup.AllOf(conditions) is { } root ? new FilterExpression { Root = root } : null;
    }

    private static FilterCondition Equal(string propertyName, string value) => new()
    {
        PropertyName = propertyName,
        Operator = FilterOperators.ByName("Equal"),
        Value = value
    };

    private Task<FastEndpoints.Void> Refuse(Result failure, CancellationToken cancellationToken)
    {
        var (statusCode, errorResponse) = ResultHttpStatusMapper.Map(failure, HttpContext);
        return Send.ResultAsync(TypedResults.Json(errorResponse, statusCode: statusCode)).WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Maps a database record to an execution record DTO.
    /// </summary>
    protected virtual PipelineExecutionRecord MapToExecutionRecord(PipelineExecutionDbRecord dbRecord) => PipelineExecutionRecordMapping.From(dbRecord);

    /// <summary>Called when fetching execution history. Override for custom logging.</summary>
    protected virtual void OnFetchingExecutionHistory(string? pipelineName) { }

    /// <summary>Called when execution history fetch fails. Override for custom logging.</summary>
    protected virtual void OnExecutionHistoryFetchFailed(string? error) { }
}
