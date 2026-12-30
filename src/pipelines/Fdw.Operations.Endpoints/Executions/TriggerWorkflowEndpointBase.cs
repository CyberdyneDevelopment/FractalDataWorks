using Fdw.Operations.Abstractions.Dispatch;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Web.Endpoints.Contracts;
using Fdw.Web.RestEndpoints.Base;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Executions;

/// <summary>
/// Endpoint to trigger a workflow execution.
/// </summary>
public abstract class TriggerWorkflowEndpointBase : TriggerEndpointBase<TriggerOperationRequest>
{
    /// <summary>Initializes a new instance of the <see cref="TriggerWorkflowEndpointBase"/> class.</summary>
    protected TriggerWorkflowEndpointBase(
        ILogger<TriggerWorkflowEndpointBase> logger,
        IExecutionTracker tracker,
        IOperationDispatcher? dispatcher = null)
        : base(logger, tracker, dispatcher)
    {
    }

    /// <inheritdoc/>
    protected override string ResourceName => "workflows";

    /// <inheritdoc/>
    protected override IExecutionItemType ItemType => ExecutionItemTypes.Workflow;

    /// <summary>Gets the permission this route asks.</summary>
    /// <remarks>
    /// Why not the base's <c>workflows:execute</c>: the catalogue holds <c>workflows:read</c>, <c>:write</c>, <c>:delete</c> and <c>:delegate</c> and no <c>:execute</c>, so no role or grant ever
    /// supplied it and the route refused every caller (FDW-9167, the class of fault FDW-9165 showed). Every other route that starts a run asks <c>pipelines:execute</c>: the pipeline
    /// triggers, the run controls and the ETL job triggers. The workflow route asks the same permission as its siblings.
    /// </remarks>
    protected override string ExecutePolicy => "pipelines:execute";
}
