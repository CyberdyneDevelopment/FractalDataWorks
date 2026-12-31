using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Operations.Endpoints.Executions;

/// <summary>
/// Endpoint to get children of an execution.
/// </summary>
public abstract class GetExecutionChildrenEndpointBase : Endpoint<ExecutionIdRequest, List<ExecutionSummaryResponse>>
{
    private readonly IExecutionTracker _tracker;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetExecutionChildrenEndpointBase"/> class.
    /// </summary>
    protected GetExecutionChildrenEndpointBase(ILogger<GetExecutionChildrenEndpointBase> logger, IExecutionTracker tracker)
    {
        EndpointLogger = logger;
        _tracker = tracker;
    }

    /// <summary>
    /// Gets the execution tracker.
    /// </summary>
    protected IExecutionTracker Tracker => _tracker;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<GetExecutionChildrenEndpointBase> EndpointLogger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/executions/{Id}/children");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("pipelines:read");
#endif
        Summary(s =>
        {
            s.Summary = "Get execution children";
            s.Description = "Returns all direct child execution items for a parent execution.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(ExecutionIdRequest req, CancellationToken ct)
    {
        
        OnFetchingChildren(req.Id);

        // First verify the execution exists
        var itemResult = await _tracker.GetItem(req.Id, ct).ConfigureAwait(false);
        if (!itemResult.HasSucceeded(out var item))
        {
            OnExecutionNotFound(req.Id);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(itemResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (item == null)
        {
            OnExecutionNotFound(req.Id);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OperationsEndpointLog<GetExecutionChildrenEndpointBase>.ExecutionChildrenExecutionNotFound(EndpointLogger, req.Id)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var childrenResult = await _tracker.GetChildren(req.Id, ct).ConfigureAwait(false);

        if (childrenResult.IsCancelled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(childrenResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!childrenResult.HasSucceeded(out var childrenResultValue))
        {
            var errorMessage = childrenResult.FailureReason().Message;
            OnChildrenFetchFailed(req.Id, errorMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(childrenResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        var children = childrenResultValue!;
        OnChildrenRetrieved(req.Id, children.Count);

        var childDtos = children
            .OrderBy(c => c.CreatedAt)
            .Select(ExecutionSummaryResponse.Of)
            .ToList();

        await Send.OkAsync(childDtos, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Called when fetching children. Override for custom logging.
    /// </summary>
    protected virtual void OnFetchingChildren(Guid id)
    {
    }

    /// <summary>
    /// Called when execution is not found. Override for custom logging.
    /// </summary>
    protected virtual void OnExecutionNotFound(Guid id)
    {
    }

    /// <summary>
    /// Called when children fetch fails. Override for custom logging.
    /// </summary>
    protected virtual void OnChildrenFetchFailed(Guid id, string error)
    {
    }

    /// <summary>
    /// Called when children are retrieved. Override for custom logging.
    /// </summary>
    protected virtual void OnChildrenRetrieved(Guid id, int count)
    {
    }
}
