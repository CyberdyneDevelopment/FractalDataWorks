using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Operations.Abstractions.Execution;

/// <summary>
/// What a caller states to start an execution item in one write (FDW-9639): the item, its first state and who started it.
/// </summary>
/// <param name="Id">
/// The item's Id, made by the caller (<c>Guid.CreateVersion7()</c>) and kept by the tracker as the item's Id, so a caller that hands the Id out before the
/// write knows it already.
/// </param>
/// <param name="ItemType">The type of the item.</param>
/// <param name="Name">The name of the item; a blank name is refused.</param>
/// <param name="StartingState">
/// The state the item is written in: Scheduled, or a later state that is not terminal (Running sets its start time). A terminal state is refused.
/// </param>
public sealed record ExecutionItemStart(Guid Id, IExecutionItemType ItemType, string Name, IExecutionStateType StartingState)
{
    /// <summary>
    /// Gets the tenant the item belongs to. Required for a root item. A child always belongs to its parent's tenant, so for a child this is null or that
    /// same tenant; a different tenant is refused.
    /// </summary>
    public Guid? TenantId { get; init; }

    /// <summary>
    /// Gets the configuration the item executes, stated exactly when the item type's <see cref="IExecutionItemType.SubjectKind"/> takes one.
    /// </summary>
    public Guid? SubjectId { get; init; }

    /// <summary>Gets when the item was due to start, or null when it was not due at a stated time.</summary>
    public DateTimeOffset? DueAt { get; init; }

    /// <summary>Gets the correlation ID for distributed tracing.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>Gets the source that triggered the execution.</summary>
    public string? TriggerSource { get; init; }

    /// <summary>Gets the execution parameters.</summary>
    public IReadOnlyDictionary<string, object?>? Parameters { get; init; }

    /// <summary>Gets the user or system that started the item, recorded on its first events.</summary>
    public string? Actor { get; init; }

    /// <summary>
    /// Gets when an item started Running started, as the caller took it, or null for the time of the write. Why the caller may state it: a start written
    /// later, with others in one batch (<see cref="IExecutionTracker.Write"/>), keeps the time it was reported.
    /// </summary>
    public DateTimeOffset? StartedAt { get; init; }
}
