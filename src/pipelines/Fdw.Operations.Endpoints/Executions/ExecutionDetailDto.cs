using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Execution;

namespace Fdw.Operations.Endpoints.Executions;

/// <summary>
/// Detailed execution response.
/// </summary>
/// <remarks>
/// <see cref="Of"/> is the one place an execution item becomes a detail; the read of one execution and the read of a run's state both use it.
/// </remarks>
public class ExecutionDetailDto
{
    /// <summary>
    /// Gets or sets the execution ID.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the parent execution ID.
    /// </summary>
    public Guid? ParentId { get; set; }

    /// <summary>
    /// Gets or sets the root execution ID.
    /// </summary>
    public Guid RootId { get; set; }

    /// <summary>
    /// Gets or sets the item type (Workflow, Job, Stage, Step, Task).
    /// </summary>
    public required string ItemType { get; set; }

    /// <summary>
    /// Gets or sets the execution name.
    /// </summary>
    public required string Name { get; set; }

    /// <summary>
    /// Gets or sets the current state.
    /// </summary>
    public required string State { get; set; }

    /// <summary>
    /// Gets or sets the correlation ID.
    /// </summary>
    public string? CorrelationId { get; set; }

    /// <summary>
    /// Gets or sets the trigger source.
    /// </summary>
    public string? TriggerSource { get; set; }

    /// <summary>
    /// Gets or sets the parameters.
    /// </summary>
    public IReadOnlyDictionary<string, object?>? Parameters { get; set; }

    /// <summary>
    /// Gets or sets when the execution was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the execution was due to start: a scheduled fire's time for a fire, and for a pipeline run the due time its start stated
    /// (<c>PipelineStart.DueAt</c>); null when it was not due at a stated time.
    /// </summary>
    public DateTimeOffset? DueAt { get; set; }

    /// <summary>
    /// Gets or sets when the execution started.
    /// </summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>
    /// Gets or sets when the execution completed.
    /// </summary>
    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>
    /// Gets or sets the result code.
    /// </summary>
    public string? ResultCode { get; set; }

    /// <summary>
    /// Gets or sets the result message.
    /// </summary>
    public string? ResultMessage { get; set; }

    /// <summary>
    /// Builds the detail of an execution item.
    /// </summary>
    /// <param name="item">The execution item.</param>
    /// <returns>The detail.</returns>
    public static ExecutionDetailDto Of(IExecutionItem item)
    {
        return new ExecutionDetailDto
        {
            Id = item.Id,
            ParentId = item.ParentId,
            RootId = item.RootId,
            ItemType = item.ItemType.Name,
            Name = item.Name,
            State = item.State.Name,
            CorrelationId = item.CorrelationId,
            TriggerSource = item.TriggerSource,
            Parameters = item.Parameters,
            CreatedAt = item.CreatedAt,
            DueAt = item.DueAt,
            StartedAt = item.StartedAt,
            CompletedAt = item.CompletedAt,
            ResultCode = item.ResultCode,
            ResultMessage = item.ResultMessage
        };
    }
}
