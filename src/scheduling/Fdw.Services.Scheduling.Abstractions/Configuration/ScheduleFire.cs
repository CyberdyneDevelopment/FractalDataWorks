using System;

namespace Fdw.Services.Scheduling.Abstractions.Configuration;

/// <summary>
/// One fire of a schedule, as the scheduler that fired it states it to the <see cref="IScheduleFireRecorder"/> (FDW-9505).
/// </summary>
/// <param name="ScheduleId">The schedule's durable Id: the fire's execution item states it as its subject.</param>
/// <param name="ScheduleName">The schedule's name, which its history rows are read by.</param>
/// <param name="TenantId">The tenant the schedule belongs to; none for a schedule that is system-wide by its own definition, whose fire has no execution item.</param>
/// <param name="PipelineName">The process the schedule runs, as the job holds it.</param>
/// <param name="TriggerType">Which kind of fire it is: an ordinary fire, a catch-up or a retry.</param>
/// <param name="RetryAttempt">The retry this fire is; 0 for a first attempt.</param>
/// <param name="ScheduledFireTime">When the fire was due (UTC): the item's due time.</param>
/// <param name="ActualFireTime">When it fired (UTC).</param>
/// <param name="DataStoreName">The data store of the schedule's container, which holds its history container.</param>
/// <param name="PathName">The path of the schedule's container.</param>
/// <param name="ScheduleContainerName">The schedule's container; its history container is <see cref="ScheduleHistoryContainers.Of"/> of it.</param>
/// <param name="ExecutingHost">The application that fired it.</param>
/// <param name="ExecutingSlot">The slot that fired it; none on a host that is not on slots.</param>
public sealed record ScheduleFire(
    Guid ScheduleId,
    string ScheduleName,
    Guid? TenantId,
    string PipelineName,
    string TriggerType,
    int RetryAttempt,
    DateTime ScheduledFireTime,
    DateTime ActualFireTime,
    string DataStoreName,
    string PathName,
    string ScheduleContainerName,
    string ExecutingHost,
    string? ExecutingSlot);
