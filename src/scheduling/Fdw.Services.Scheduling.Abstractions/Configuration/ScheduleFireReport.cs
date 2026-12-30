using System;

namespace Fdw.Services.Scheduling.Abstractions.Configuration;

/// <summary>A fire of a schedule as the recorder wrote it (FDW-9494), reported to the evaluations that judge the schedule's fires.</summary>
/// <param name="ScheduleId">The schedule's durable Id.</param>
/// <param name="ScheduleName">The schedule's name.</param>
/// <param name="TenantId">The schedule's tenant; none is refused, because an evaluation belongs to a tenant.</param>
/// <param name="ScheduledAt">When the schedule was due to fire.</param>
/// <param name="TriggeredAt">When the fire ran.</param>
/// <param name="Started">Whether the fire started a run.</param>
/// <param name="ConsecutiveFailures">How many fires in a row failed to start a run, this one counted.</param>
public sealed record ScheduleFireReport(
    Guid ScheduleId, string ScheduleName, Guid? TenantId, DateTimeOffset ScheduledAt, DateTimeOffset TriggeredAt, bool Started, long ConsecutiveFailures);
