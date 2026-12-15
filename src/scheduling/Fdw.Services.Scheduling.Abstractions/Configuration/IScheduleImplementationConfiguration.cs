using System;
using System.Collections.Generic;
using Fdw.Configuration;

namespace Fdw.Services.Scheduling.Abstractions.Configuration;

/// <summary>
/// The contract every Schedule implementation carries.
/// </summary>
/// <remarks>
/// The marker is what keeps the domain closed: only a configuration carrying it can be
/// registered against this domain or handed back by a read of it.
/// <para>
/// It also carries <see cref="IScheduleDefinition"/> — what a schedule IS, independent of which
/// trigger kind it is — so a caller handed the implementation by a domain read can ask the questions
/// a schedule answers without knowing the kind.
/// </para>
/// <para>
/// Why every trigger kind's fields sit on one contract: they share one
/// <c>sched.ScheduleConfiguration</c> row rather than each kind having a table of its own, and the
/// domain row's <c>Implementation</c> selects which of them apply.
/// </para>
/// </remarks>
public interface IScheduleImplementationConfiguration : IImplementationConfiguration, IScheduleDefinition
{
    /// <summary>Gets or sets the schedule's description.</summary>
    string? Description { get; set; }

    /// <summary>Gets or sets the cron expression, when the trigger kind is Cron.</summary>
    string? CronExpression { get; set; }

    /// <summary>Gets or sets the interval in seconds, when the trigger kind is Interval.</summary>
    int? IntervalSeconds { get; set; }

    /// <summary>Gets or sets the instant to run at, when the trigger kind is Once.</summary>
    DateTimeOffset? OneTimeDateTime { get; set; }

    /// <summary>Gets or sets the event that fires the schedule, when the trigger kind is event-driven.</summary>
    string? EventName { get; set; }

    /// <summary>Gets or sets the IANA time zone the schedule is evaluated in.</summary>
    string TimeZoneId { get; set; }

    /// <summary>
    /// Gets or sets what the scheduler does with a cron fire time of this schedule that passed while it was down (FDW-3788): the name of a <c>MissedFireRules</c> option, Skip or FireOnce.
    /// Required on every schedule, with no default. It applies to a Cron schedule only: an Interval schedule counts its interval from the moment the scheduler starts and a Once schedule
    /// fires at its time, so neither has fire times to miss.
    /// </summary>
    string MissedFireRule { get; set; }

    /// <summary>Gets or sets how many times a failed run is retried.</summary>
    int MaxRetries { get; set; }

    /// <summary>Gets or sets the delay between retries, in seconds.</summary>
    int RetryDelaySeconds { get; set; }

    /// <summary>Gets or sets how long a run may take before it is abandoned, in seconds.</summary>
    int? TimeoutSeconds { get; set; }

    /// <summary>
    /// Gets or sets the name of the platform's HTTP connection the schedule's fires are sent to: the host that runs its pipeline.
    /// None for a schedule whose fires go where the scheduler host's <c>PipelineJobDispatch</c> row sends them.
    /// </summary>
    string? DispatchConnectionName { get; set; }

    /// <summary>
    /// Gets or sets the stored grant the schedule's runs act under (FDW-6144): the id of a <c>pipe.RunGrant</c>, which holds the person the runs act as, what they may do while the person is away and
    /// when that ends. None for a schedule whose runs act as no person, as they always have.
    /// </summary>
    Guid? RunGrantId { get; set; }

    /// <summary>
    /// Gets or sets how many fires of the schedule in a row failed to start a run (FDW-6144): the one value the scheduler's recorder keeps and reports to the schedule's evaluations after each fire. A fire
    /// that fails adds one, a fire that does not starts the count again, and enabling a paused schedule starts it again.
    /// </summary>
    int ConsecutiveFailures { get; set; }

    /// <summary>Gets or sets when an evaluation paused the schedule (FDW-6144); none for a schedule no evaluation paused, or one a person has enabled again.</summary>
    DateTimeOffset? PausedAt { get; set; }

    /// <summary>Gets or sets why an evaluation paused the schedule (FDW-6144): the evaluation, its rule and the values it matched on; none when <see cref="PausedAt"/> is none.</summary>
    string? PausedReason { get; set; }

    /// <summary>
    /// Enables or disables the schedule as a person does (FDW-6144). Enabling a schedule that was disabled clears what a pause recorded (<see cref="PausedAt"/>, <see cref="PausedReason"/>) and starts
    /// the count of failed fires again, so a schedule a person enables is judged afresh.
    /// </summary>
    /// <param name="enabled">Whether the schedule is to run.</param>
    void ChangeEnabled(bool enabled);

    /// <summary>
    /// Gets or sets the run parameters the schedule passes to its pipeline on every run, by name.
    /// </summary>
    IDictionary<string, string?> Parameters { get; set; }

    /// <summary>Gets the names of the roles the schedule's runs act with (FDW-1161): the roles its creator named.</summary>
    IReadOnlyList<string> RunRoleNames { get; }

    /// <summary>Replaces the roles the schedule's runs act with (FDW-1161), whole: what is not named is no longer recorded.</summary>
    /// <param name="roleNames">The roles to record, already judged for the creator holding them.</param>
    void ReplaceRunRoles(IReadOnlyList<string> roleNames);

    /// <summary>Gets or sets whether this is the current active version of the record.</summary>
    bool IsCurrent { get; set; }

    /// <summary>Gets or sets whether this record has been soft-deleted.</summary>
    bool IsDeleted { get; set; }

    /// <summary>Gets or sets the original creation date from the source system (if migrated).</summary>
    DateTimeOffset? SrcCreateDate { get; set; }

    /// <summary>Gets the timestamp when the record was created.</summary>
    DateTimeOffset CreateDate { get; set; }

    /// <summary>Gets the database user who created the record.</summary>
    string CreateBy { get; set; }

    /// <summary>Gets the application user on whose behalf the record was created.</summary>
    string CreateOnBehalfOf { get; set; }

    /// <summary>Gets or sets the timestamp when the record was last modified.</summary>
    DateTimeOffset ModifyDate { get; set; }

    /// <summary>Gets or sets the database user who last modified the record.</summary>
    string ModifyBy { get; set; }

    /// <summary>Gets or sets the application user on whose behalf the record was last modified.</summary>
    string ModifyOnBehalfOf { get; set; }
}
