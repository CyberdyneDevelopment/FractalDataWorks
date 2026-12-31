using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Operations.Endpoints.Executions;

/// <summary>
/// Endpoint to get execution details by ID.
/// </summary>
public abstract class GetExecutionEndpointBase : Endpoint<ExecutionIdRequest, ExecutionDetailDto>
{
    private readonly IExecutionTracker _tracker;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetExecutionEndpointBase"/> class.
    /// </summary>
    protected GetExecutionEndpointBase(ILogger<GetExecutionEndpointBase> logger, IExecutionTracker tracker)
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
    protected ILogger<GetExecutionEndpointBase> EndpointLogger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/executions/{Id}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("pipelines:read");
#endif
        Summary(s =>
        {
            s.Summary = "Get execution by ID";
            s.Description = "Returns detailed information about a specific execution.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(ExecutionIdRequest req, CancellationToken ct)
    {
        
        OnFetchingExecution(req.Id);

        var result = await _tracker.GetItem(req.Id, ct).ConfigureAwait(false);

        if (!result.HasSucceeded(out var resultValue))
        {
            OnExecutionFetchFailed(req.Id, result.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        var execution = resultValue;
        if (execution == null)
        {
            OnExecutionNotFound(req.Id);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OperationsEndpointLog<GetExecutionEndpointBase>.GetExecutionExecutionNotFound(EndpointLogger, req.Id)), HttpContext)).ConfigureAwait(false);
            return;
        }

        OnExecutionRetrieved(req.Id);

        await Send.OkAsync(MapToDetailDto(execution), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Maps an execution item to a detail DTO.
    /// </summary>
    protected virtual ExecutionDetailDto MapToDetailDto(IExecutionItem item) => ExecutionDetailDto.Of(item);

    /// <summary>
    /// Called when fetching an execution. Override for custom logging.
    /// </summary>
    protected virtual void OnFetchingExecution(Guid id)
    {
    }

    /// <summary>
    /// Called when execution fetch fails. Override for custom logging.
    /// </summary>
    protected virtual void OnExecutionFetchFailed(Guid id, string? error)
    {
    }

    /// <summary>
    /// Called when execution is not found. Override for custom logging.
    /// </summary>
    protected virtual void OnExecutionNotFound(Guid id)
    {
    }

    /// <summary>
    /// Called when execution is retrieved. Override for custom logging.
    /// </summary>
    protected virtual void OnExecutionRetrieved(Guid id)
    {
    }
}
