using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Execution.Abstractions.OptionTypes;
using Fdw.Services.Buffering;

namespace Fdw.Services.Scheduling.Abstractions.Configuration;

/// <summary>
/// Records a schedule's fire for the framework (FDW-9505): an execution item of type ScheduleFire while it runs, and the schedule's history row when it ends.
/// </summary>
/// <remarks>
/// A scheduler calls <see cref="Opened"/> as the fire starts and passes the item's Id on as the parent of the run it starts, then <see cref="Closed"/> with
/// how the fire ended. What the item records (its subject, its due time and its end) is read through <c>IExecutionTracker</c>; the history row keeps the
/// schedule's own history read answering as before.
/// </remarks>
[MustStayInline("The schedule's history: the next fire of the schedule reads it (Last), so a fire's history is written before the scheduler goes on.")]
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IScheduleFireRecorder
{
    /// <summary>
    /// Opens the fire's execution item: a ScheduleFire whose subject is the schedule and which was due at the fire's scheduled time, moved to Running.
    /// </summary>
    /// <param name="fire">The fire.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>
    /// The item's Id; none for the fire of a schedule that states no tenant, since an execution item always belongs to one; a failure, already logged,
    /// when it could not be opened. The fire goes on without an item either way.
    /// </returns>
    Task<Result<Guid?>> Opened(ScheduleFire fire, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends the fire: closes its item with the state the outcome declares (<see cref="IProcessState.ClosesWith"/>) and writes the schedule's history row.
    /// </summary>
    /// <param name="fire">The fire.</param>
    /// <param name="fireItemId">The item <see cref="Opened"/> answered; none when it could not open one, and then only the history row is written.</param>
    /// <param name="outcome">How the fire ended: the final state of what it dispatched, Failed when the dispatch failed, or Skipped when a policy held the schedule.</param>
    /// <param name="reason">
    /// The failed result that says why the fire failed or was skipped; none for a fire that did its work. The item is closed with its
    /// <c>ReasonCode</c> (a relayed downstream's own code first, so a refused ETL trigger closes the fire with the ETL host's code) and the text
    /// of its <c>FailureReason</c>; the history row keeps the text.
    /// </param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>Success; a failure, already logged, when the item could not be closed or the history row could not be written. Each is tried either way.</returns>
    Task<Result> Closed(ScheduleFire fire, Guid? fireItemId, IProcessState outcome, Result? reason, CancellationToken cancellationToken = default);
}
