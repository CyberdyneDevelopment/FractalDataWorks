using System;
using System.Collections.Generic;
using Fdw.Services.Pipelines.Clients.Abstractions;

namespace Fdw.Services.Scheduling.Endpoints;

/// <summary>
/// Summary DTO for a schedule, used in list views.
/// </summary>
public class ScheduleSummaryDto
{
    /// <summary>Gets or sets the schedule ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the schedule name.</summary>
    public required string Name { get; set; }

    /// <summary>Gets or sets the logical id of the pipeline the schedule runs (FDW-1088).</summary>
    public required Guid PipelineId { get; set; }

    /// <summary>Gets or sets the pipeline's name as it was when the schedule was saved, for display.</summary>
    public required string PipelineName { get; set; }

    /// <summary>Gets or sets the scheduler type.</summary>
    public required string SchedulerType { get; set; }

    /// <summary>Gets or sets whether the schedule is enabled.</summary>
    public bool IsEnabled { get; set; }

    /// <summary>Gets or sets the next scheduled run time.</summary>
    public DateTimeOffset? NextRunTime { get; set; }

    /// <summary>Gets or sets the last time this schedule ran.</summary>
    public DateTimeOffset? LastRunTime { get; set; }

    /// <summary>Gets or sets the cron expression for cron-based schedules.</summary>
    public string? CronExpression { get; set; }

    /// <summary>Gets or sets the interval in seconds for interval-based schedules.</summary>
    public int? IntervalSeconds { get; set; }

    /// <summary>Gets or sets the event an Event schedule waits for (FDW-8584); null for the other kinds.</summary>
    public string? EventName { get; set; }

    /// <summary>Gets or sets the time a Once schedule fires at (FDW-8584); null for the other kinds.</summary>
    public DateTimeOffset? OneTimeDateTime { get; set; }

    /// <summary>Gets or sets the time zone the schedule's times are expressed in.</summary>
    public string? TimeZoneId { get; set; }

    /// <summary>Gets or sets what the scheduler does with a cron fire time that passed while it was down: Skip or FireOnce (FDW-3788).</summary>
    public string MissedFireRule { get; set; } = string.Empty;

    /// <summary>Gets or sets the creation timestamp.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets the user who created the record.</summary>
    public string CreatedBy { get; set; } = string.Empty;

    /// <summary>Gets or sets the user who last modified the record.</summary>
    public string ModifiedBy { get; set; } = string.Empty;

    /// <summary>Gets or sets the application user on whose behalf the record was created.</summary>
    public string CreatedOnBehalfOf { get; set; } = string.Empty;

    /// <summary>Gets or sets the application user on whose behalf the record was last modified.</summary>
    public string ModifiedOnBehalfOf { get; set; } = string.Empty;

    /// <summary>Gets or sets the run parameter values the schedule passes to its pipeline on each run.</summary>
    public IList<PipelineParameterValue>? Parameters { get; set; }

    /// <summary>Gets or sets the names of the roles the schedule's runs act with (FDW-1161).</summary>
    public IList<string>? RunRoles { get; set; }

    /// <summary>Gets or sets the grant the schedule's runs act under (FDW-6144); none when they act as the schedule's tenant.</summary>
    public Guid? RunGrantId { get; set; }

    /// <summary>Gets or sets when an evaluation paused the schedule (FDW-6144); none for a schedule none paused. Together with <see cref="PausedReason"/> it tells a person the rule paused it, not a colleague.</summary>
    public DateTimeOffset? PausedAt { get; set; }

    /// <summary>Gets or sets why an evaluation paused the schedule: the evaluation, its rule and the values it matched on; none when <see cref="PausedAt"/> is none.</summary>
    public string? PausedReason { get; set; }
}
