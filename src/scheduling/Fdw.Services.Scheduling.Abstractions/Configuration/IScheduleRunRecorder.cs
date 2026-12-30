using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Scheduling.Abstractions.Configuration;

/// <summary>
/// Records what a scheduled fire did to its schedule: when it last ran, how it ended and when it runs next (FDW-4598).
/// </summary>
/// <remarks>
/// The three fields live on the schedule's implementation row, so the write goes through the provider that owns that container and not through whatever container a job
/// was told to write. It changes those columns on the current row and writes no new version. The update restamps the row's ModifyDate like any other UPDATE; nothing in scheduling reads ModifyDate as a version key.
/// </remarks>
public interface IScheduleRunRecorder
{
    /// <summary>Records a fire on the current row of a schedule.</summary>
    /// <param name="schedule">The schedule the fire is of, as it was read for this fire: its durable Id, name, tenant and the count of failed fires so far.</param>
    /// <param name="scheduledAt">When the schedule was due to fire (FDW-9494): a fire's evaluations judge it with this.</param>
    /// <param name="lastRunTime">When the fire ran.</param>
    /// <param name="nextRunTime">When the schedule fires next; null when it does not.</param>
    /// <param name="lastRunStatus">How the fire ended.</param>
    /// <param name="fireFailed">Whether the fire failed to start a run (FDW-6144): a failed fire adds one to the schedule's count of failed fires in a row, any other fire starts the count again.
    /// The caller states it, so no status name is matched here. The count is then reported to the evaluations that judge the schedule.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success; a coded failure when the schedule has no current row, the write fails, or the evaluations that judge the count could not be read or judged (the fire's outcome is written first and stands).</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> RecordRun(
        IScheduleImplementationConfiguration schedule, DateTimeOffset scheduledAt, DateTimeOffset lastRunTime, DateTimeOffset? nextRunTime, string lastRunStatus, bool fireFailed,
        CancellationToken cancellationToken = default);
}
