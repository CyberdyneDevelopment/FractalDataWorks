using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Execution;

/// <summary>
/// Service for tracking execution of workflows, jobs, and other hierarchical items.
/// </summary>
/// <remarks>
/// Every item belongs to one tenant, and every read and control is scoped to the caller: a system
/// context reaches every item, a caller acting in the global tenant reaches every item, a caller acting
/// in a tenant reaches that tenant's items only, and a caller with no tenant reaches none. An item the
/// caller may not reach answers exactly as an item that does not exist.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IExecutionTracker
{
    /// <summary>
    /// Creates a new execution item.
    /// </summary>
    /// <param name="itemType">The type of execution item.</param>
    /// <param name="name">The name of the execution item.</param>
    /// <param name="tenantId">
    /// The tenant the execution belongs to. Required for a root item: an item without a tenant is refused,
    /// never stored as everybody's. A child always belongs to its parent's tenant, so for a child this is
    /// either null or that same tenant; a different tenant is refused. A caller acting in one tenant may
    /// only create items for that tenant.
    /// </param>
    /// <param name="subjectId">
    /// The Id of the configuration the item executes (FDW-9505): the pipeline for a Job or a Pipeline, the schedule for a ScheduleFire. Stated exactly when
    /// the item type's <see cref="IExecutionItemType.SubjectKind"/> takes one: a create without it, or with the empty Id, is refused
    /// (OPERATIONS-20032), and a create that states one for a type whose kind takes none is refused (OPERATIONS-20033).
    /// </param>
    /// <param name="dueAt">When the item was due to start (FDW-9505), such as a fire's scheduled time; null when it was not due at a stated time.</param>
    /// <param name="parentId">The parent execution item ID, if any.</param>
    /// <param name="correlationId">The correlation ID for distributed tracing.</param>
    /// <param name="triggerSource">The source that triggered this execution.</param>
    /// <param name="parameters">The execution parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created execution item.</returns>
    Task<Result<IExecutionItem>> CreateItem(
        IExecutionItemType itemType,
        string name,
        Guid? tenantId,
        Guid? subjectId,
        DateTimeOffset? dueAt,
        Guid? parentId = null,
        string? correlationId = null,
        string? triggerSource = null,
        IReadOnlyDictionary<string, object?>? parameters = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Transitions an execution item to a new state.
    /// </summary>
    /// <param name="executionItemId">The execution item ID.</param>
    /// <param name="newState">The new state.</param>
    /// <param name="message">Optional message describing the transition.</param>
    /// <param name="actor">The user or system causing the transition.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result indicating success or failure with reason.</returns>
    Task<Result> TransitionState(
        Guid executionItemId,
        IExecutionStateType newState,
        string? message = null,
        string? actor = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Records an event for an execution item.
    /// </summary>
    /// <param name="executionItemId">The execution item ID.</param>
    /// <param name="eventType">The type of event.</param>
    /// <param name="message">The event message.</param>
    /// <param name="data">Optional event data.</param>
    /// <param name="actor">The user or system causing the event.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result indicating success or failure.</returns>
    Task<Result<IExecutionEvent>> RecordEvent(
        Guid executionItemId,
        string eventType,
        string? message = null,
        IReadOnlyDictionary<string, object?>? data = null,
        string? actor = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Completes an execution item with a result.
    /// </summary>
    /// <param name="executionItemId">The execution item ID.</param>
    /// <param name="success">Whether the execution was successful.</param>
    /// <param name="resultCode">The result code.</param>
    /// <param name="resultMessage">The result message.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result indicating success or failure.</returns>
    Task<Result> Complete(
        Guid executionItemId,
        bool success,
        string? resultCode = null,
        string? resultMessage = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends an execution item in a terminal state (FDW-3787): the state a host's stop or loss gives it (Interrupted), the one a person's cancel gives it
    /// (Cancelled), the one an outcome names (FDW-6065: Completed, Failed or Cancelled), or the state a process state closes its item with (FDW-9505,
    /// <c>IProcessState.ClosesWith</c>). The state says whether the end was a success. <see cref="Complete"/> is the shorthand for Completed or Failed.
    /// </summary>
    /// <param name="executionItemId">The execution item ID.</param>
    /// <param name="finalState">The terminal state the item ends in; a state that is not terminal is refused.</param>
    /// <param name="resultCode">The result code.</param>
    /// <param name="resultMessage">The result message.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result indicating success or failure.</returns>
    Task<Result> Close(
        Guid executionItemId,
        IExecutionStateType finalState,
        string? resultCode = null,
        string? resultMessage = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Holds an item the caller may change (FDW-9639): one read, scoped to the caller, after which its changes read neither the item nor the caller's tenants
    /// again. Its next event number is not known (<see cref="HeldExecutionItem.NextSequence"/> is null), since others may write its events too.
    /// </summary>
    /// <param name="executionItemId">The execution item ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The held item; a failure when it is not one the caller may change, answered as not found, or when it could not be read.</returns>
    Task<Result<HeldExecutionItem>> Hold(
        Guid executionItemId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an execution item and its first events in one transaction (FDW-9639): the item in the starting state the caller states, a <c>Created</c> event
    /// and, when that state is not Scheduled, a <c>StateChange</c> event from Scheduled to it. The item keeps the Id the caller states.
    /// </summary>
    /// <remarks>
    /// The same rules as the create by type and name: a blank name, a subject the item type does not take or a missing one it does, a parent that cannot
    /// contain the item's type and a terminal starting state are refused. A child takes its held parent's tenant, and a stated different one is refused; the
    /// parent is not read again. A root states its tenant, which must be one the caller changes.
    /// </remarks>
    /// <param name="start">What the caller states of the item.</param>
    /// <param name="parent">The held parent, or null for a root item.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The held item, with the number its next event takes.</returns>
    Task<Result<HeldExecutionItem>> CreateItem(
        ExecutionItemStart start,
        HeldExecutionItem? parent,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a held item to a new state (FDW-9639) in one transaction: the update changes the item only while it is still in the state the caller holds, and
    /// the <c>StateChange</c> event is written with it. An item another writer moved first is refused (OPERATIONS-49639) and never overwritten.
    /// </summary>
    /// <param name="item">The held item.</param>
    /// <param name="newState">The new state; a move the held state does not allow is refused.</param>
    /// <param name="message">Optional message describing the transition.</param>
    /// <param name="actor">The user or system causing the transition.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The held item in its new state.</returns>
    Task<Result<HeldExecutionItem>> TransitionState(
        HeldExecutionItem item,
        IExecutionStateType newState,
        string? message = null,
        string? actor = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends a held item in a terminal state (FDW-9639) in one transaction: one update of its state, end time, duration and result, made only while the item
    /// is still in the state the caller holds, and the <c>StateChange</c> event. A state that is not terminal, an end time that is not stated and an item
    /// that has already ended are refused. The notification rules hear the end of a root item, as with
    /// <see cref="Close(Guid, IExecutionStateType, string?, string?, CancellationToken)"/>.
    /// </summary>
    /// <param name="item">The held item.</param>
    /// <param name="finalState">The terminal state the item ends in.</param>
    /// <param name="completedAt">
    /// When the item ended, as the caller took it: the item keeps it as its end time and measures its duration to it, so an end written later, in the
    /// background, is not moved to the time of the write.
    /// </param>
    /// <param name="resultCode">The result code.</param>
    /// <param name="resultMessage">The result message.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The held item in its final state.</returns>
    Task<Result<HeldExecutionItem>> Close(
        HeldExecutionItem item,
        IExecutionStateType finalState,
        DateTimeOffset completedAt,
        string? resultCode = null,
        string? resultMessage = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a batch of events on a held item in one transaction (FDW-9639), an insert for each 100 of them. They are numbered in their
    /// order from the held item's next number, or from one read of its newest number when the held item does not know it. An empty batch writes nothing.
    /// </summary>
    /// <remarks>
    /// When another writer took one of the numbers first, the newest number is read again and the batch is written after it, up to the number of attempts the
    /// Operations option declares (<c>ExecutionEventAttempts</c>); each retry is logged, and past the last the batch is refused (OPERATIONS-49641).
    /// </remarks>
    /// <param name="item">The held item.</param>
    /// <param name="events">The events, in the order they are numbered.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The held item, with the number its next event takes.</returns>
    Task<Result<HeldExecutionItem>> RecordEvents(
        HeldExecutionItem item,
        IReadOnlyList<ExecutionEventEntry> events,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the starts, events and ends of several held items in one transaction: the new items, parents first; one update for each item the batch ends
    /// that it did not start, made only while the item is still in the state the caller holds; and every event. An insert takes up to 100 rows. It writes what
    /// <see cref="CreateItem(ExecutionItemStart, HeldExecutionItem?, CancellationToken)"/>, <see cref="RecordEvents"/> and
    /// <see cref="Close(HeldExecutionItem, IExecutionStateType, DateTimeOffset, string?, string?, CancellationToken)"/> would write, in the order of the batch,
    /// and refuses what they would refuse.
    /// </summary>
    /// <remarks>
    /// The batch is written whole or not at all: a write that is refused, an item another writer moved first and an event number another writer took first
    /// each refuse the whole batch, and nothing of it is written. Why no retry: the caller can write the batch one write at a time, and each of those retries a
    /// taken number. An item whose held next event number is not known is read once for it.
    /// </remarks>
    /// <param name="writes">The writes, one for each item, in order; an item a write starts under another the batch starts comes after it.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The held items as the batch wrote them, in the order of the writes.</returns>
    Task<Result<IReadOnlyList<HeldExecutionItem>>> Write(
        IReadOnlyList<ExecutionItemWrite> writes,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets an execution item by ID.
    /// </summary>
    /// <param name="executionItemId">The execution item ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The execution item, or a failure result if not found.</returns>
    Task<Result<IExecutionItem>> GetItem(
        Guid executionItemId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets all events for an execution item.
    /// </summary>
    /// <param name="executionItemId">The execution item ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The list of events.</returns>
    Task<Result<IReadOnlyList<IExecutionEvent>>> GetEvents(
        Guid executionItemId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets child execution items for a parent.
    /// </summary>
    /// <param name="parentId">The parent execution item ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The list of child execution items.</returns>
    Task<Result<IReadOnlyList<IExecutionItem>>> GetChildren(
        Guid parentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets all execution items with the specified correlation ID.
    /// </summary>
    /// <param name="correlationId">The correlation ID to search for.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of execution items with matching correlation ID.</returns>
    Task<Result<IReadOnlyList<IExecutionItem>>> GetItems(
        string correlationId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists execution items with pagination and optional filters.
    /// </summary>
    /// <param name="page">Page number (1-based).</param>
    /// <param name="pageSize">Number of items per page.</param>
    /// <param name="itemType">Optional filter by execution item type.</param>
    /// <param name="state">Optional filter by current state.</param>
    /// <param name="correlationId">Optional filter by correlation ID.</param>
    /// <param name="rootId">Optional filter by root execution: the run itself and everything under it (FDW-1690).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paged result of execution items.</returns>
    Task<Result<IPagedResponse<IExecutionItem>>> ListExecutions(
        int page = 1,
        int pageSize = 50,
        IExecutionItemType? itemType = null,
        IExecutionStateType? state = null,
        string? correlationId = null,
        Guid? rootId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the latest run of each of a set of pipelines, read as the caller (FDW-4350).
    /// </summary>
    /// <remarks>
    /// The number of requests does not grow with the number of pipelines: the names are read in pieces of the chunk size the Operations option declares
    /// (<c>OperationsServiceTypes.LatestRunsChunkSize</c>), a fixed number of requests per piece. A run is the latest of its pipeline by the time its
    /// run row was written, not by when it started, since a run that is queued has not started. Child runs count as runs of their own pipelines.
    /// A tenant-scoped caller sees only the runs of its tenant; a caller that reaches every tenant sees the newest run of a name across them.
    /// </remarks>
    /// <param name="pipelineNames">The names of the pipelines; a blank name is refused.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The latest run of each pipeline that has one the caller may see, by pipeline name. A pipeline that has no run, or none the caller may see, is
    /// absent from the answer: that is "none", not a failure.
    /// </returns>
    Task<Result<IReadOnlyDictionary<string, IExecutionItem>>> GetLatestRuns(
        IReadOnlyCollection<string> pipelineNames,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the items of a type that have not ended (FDW-9505): no <see cref="IExecutionItem.CompletedAt"/>, newest created first.
    /// </summary>
    /// <param name="itemType">The type of the items.</param>
    /// <param name="subjectId">The configuration the items execute, or null for the items of every subject.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The items the caller reaches; none is an empty list.</returns>
    Task<Result<IReadOnlyList<IExecutionItem>>> Running(
        IExecutionItemType itemType,
        Guid? subjectId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the newest items of a type and subject that have ended (FDW-9505), the latest <see cref="IExecutionItem.CompletedAt"/> first.
    /// </summary>
    /// <param name="itemType">The type of the items.</param>
    /// <param name="subjectId">The configuration the items execute.</param>
    /// <param name="count">How many to read; a count below 1 is refused (OPERATIONS-20034).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>At most <paramref name="count"/> items the caller reaches, in order; fewer when the subject has fewer.</returns>
    Task<Result<IReadOnlyList<IExecutionItem>>> NewestEnded(
        IExecutionItemType itemType,
        Guid subjectId,
        int count,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the newest item of a type and subject, ended or not (FDW-9505): a schedule's last fire, a pipeline's last run.
    /// </summary>
    /// <param name="itemType">The type of the item.</param>
    /// <param name="subjectId">The configuration the item executes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>What was found: its <see cref="ExecutionItemFound.Found"/> is empty when the subject has no item the caller reaches, never null.</returns>
    Task<Result<ExecutionItemFound>> Last(
        IExecutionItemType itemType,
        Guid subjectId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the items of a type that ended in a window (FDW-9505): <see cref="IExecutionItem.CompletedAt"/> at or after <paramref name="from"/> and before
    /// <paramref name="to"/>, the latest first.
    /// </summary>
    /// <param name="itemType">The type of the items.</param>
    /// <param name="subjectId">The configuration the items execute, or null for the items of every subject.</param>
    /// <param name="from">The start of the window, included.</param>
    /// <param name="to">The end of the window, excluded; a window whose start is not before its end is refused (OPERATIONS-20031).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The items the caller reaches; none is an empty list.</returns>
    Task<Result<IReadOnlyList<IExecutionItem>>> EndedBetween(
        IExecutionItemType itemType,
        Guid? subjectId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default);
}
