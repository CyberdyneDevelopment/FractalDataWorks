using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Scheduling.Abstractions.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Abstractions.OptionTypes;

/// <summary>
/// Abstract base class for trigger types that define HOW a schedule determines WHEN to execute.
/// </summary>
public abstract class TriggerTypeBase : TypeOptionBase<TriggerTypeBase>, ITypeOption<int, TriggerTypeBase>, ITriggerType
{
    /// <summary>
    /// Gets a value indicating whether this trigger type requires schedule persistence.
    /// </summary>
    /// <value>
    /// <c>true</c> if the trigger type needs to store schedule state between executions;
    /// <c>false</c> if it's stateless or ephemeral.
    /// </value>
    /// <remarks>
    /// <list type="bullet">
    ///   <item><description><strong>Requires schedule</strong>: Cron, Interval, Once (need to track next execution)</description></item>
    ///   <item><description><strong>No schedule needed</strong>: Manual, Event (triggered externally)</description></item>
    /// </list>
    /// </remarks>
    public bool RequiresSchedule { get; }

    /// <summary>
    /// Gets a value indicating whether this trigger type executes immediately upon creation.
    /// </summary>
    /// <value>
    /// <c>true</c> if the trigger should fire immediately when first created;
    /// <c>false</c> if it waits for its calculated next execution time.
    /// </value>
    /// <remarks>
    /// <list type="bullet">
    ///   <item><description><strong>Immediate execution</strong>: Manual, Immediate, Event-driven triggers</description></item>
    ///   <item><description><strong>Scheduled execution</strong>: Cron, Interval, Once (wait for proper time)</description></item>
    /// </list>
    /// </remarks>
    public bool IsImmediate { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="TriggerTypeBase"/> class.
    /// </summary>
    /// <param name="name">The name of this trigger type.</param>
    /// <param name="requiresSchedule">Whether this trigger type requires schedule persistence.</param>
    /// <param name="isImmediate">Whether this trigger type executes immediately upon creation.</param>
    /// <param name="description">What this trigger type does, in one sentence a person reads when choosing a schedule type.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="name"/> is null.</exception>
    /// <remarks>
    /// The constructor validates that the name is not null and initializes the trigger type
    /// characteristics that determine its scheduling behavior.
    /// </remarks>
    protected TriggerTypeBase(string name, bool requiresSchedule, bool isImmediate, string description)
        : base(name, name, description, string.Empty)
    {
        RequiresSchedule = requiresSchedule;
        IsImmediate = isImmediate;
    }

    /// <summary>
    /// Validates that the trigger configuration is valid for this trigger type.
    /// </summary>
    /// <param name="trigger">The trigger configuration to validate.</param>
    /// <returns>
    /// A result indicating whether the trigger is valid. Success result if valid,
    /// error result with validation messages if invalid.
    /// </returns>
    /// <remarks>
    /// <para>
    /// This method validates trigger-type-specific configuration parameters:
    /// </para>
    /// <list type="bullet">
    ///   <item><description><strong>Cron triggers</strong>: Validate cron expression syntax and timezone</description></item>
    ///   <item><description><strong>Interval triggers</strong>: Validate interval is positive, start delay is valid</description></item>
    ///   <item><description><strong>Once triggers</strong>: Validate execution time is in the future</description></item>
    ///   <item><description><strong>Manual triggers</strong>: Validate minimal configuration requirements</description></item>
    /// </list>
    /// <para>
    /// The validation should be comprehensive enough to catch configuration errors early,
    /// before the trigger is used in production scheduling.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Validate a cron trigger
    /// var result = cronTrigger.ValidateTrigger(trigger);
    /// if (result.Error)
    /// {
    ///     // Handle validation errors - invalid cron expression, bad timezone, etc.
    ///     Logger.LogError("Cron trigger validation failed: {Messages}", result.Messages);
    /// }
    /// 
    /// // Validate an interval trigger
    /// var result = intervalTrigger.ValidateTrigger(trigger);
    /// if (result.Error)
    /// {
    ///     // Handle validation errors - negative interval, invalid configuration format
    ///     Logger.LogError("Interval trigger validation failed: {Messages}", result.Messages);
    /// }
    /// </code>
    /// </example>
    [ExcludeFromCodeCoverage] // Abstract method - implementation coverage tested in derived classes
    public abstract IGenericResult ValidateTrigger(IGenericTrigger trigger);

    /// <summary>
    /// Calculates the next run time for the specified trigger, returning a structured result.
    /// </summary>
    /// <param name="trigger">The trigger configuration containing parameters for execution calculation.</param>
    /// <param name="lastExecution">The timestamp of the last execution, or null if never executed.</param>
    /// <returns>
    /// A result containing the next execution time as a <see cref="DateTimeOffset"/> in UTC,
    /// or a failure result if the next run time cannot be determined (e.g., for Manual triggers
    /// or when configuration is invalid).
    /// </returns>
    /// <remarks>
    /// <para>
    /// This method wraps the execution time calculation in the FDW result pattern, providing
    /// structured error information when the next run time cannot be computed:
    /// </para>
    /// <list type="bullet">
    ///   <item><description><strong>Cron triggers</strong>: Parse cron expression, compute next occurrence from reference time</description></item>
    ///   <item><description><strong>Interval triggers</strong>: Add interval to last execution (or start time / now if no last execution)</description></item>
    ///   <item><description><strong>Once triggers</strong>: Return configured execution time; failure if already executed</description></item>
    ///   <item><description><strong>Manual triggers</strong>: Always returns a failure — manual triggers do not auto-schedule</description></item>
    /// </list>
    /// </remarks>
    [ExcludeFromCodeCoverage] // Abstract method - implementation coverage tested in derived classes
    public abstract IGenericResult<DateTimeOffset> GetNextRunTime(IGenericTrigger trigger, DateTime? lastExecution);

    /// <summary>
    /// Reads the time zone a trigger states (FDW-8150): nothing assumes UTC, so a trigger that states none, or one that does not exist, is refused with a coded message.
    /// </summary>
    /// <param name="trigger">The trigger.</param>
    /// <param name="key">The configuration key that holds the time zone's identifier.</param>
    /// <param name="logger">Records the refusal.</param>
    /// <returns>The stated time zone, or the failure that says which key is missing or which identifier is unknown.</returns>
    protected static IGenericResult<TimeZoneInfo> StatedTimeZone(IGenericTrigger trigger, string key, ILogger logger)
    {
        if (trigger.Configuration == null
            || !trigger.Configuration.TryGetValue(key, out var stated)
            || stated is not string identifier
            || string.IsNullOrWhiteSpace(identifier))
        {
            return GenericResult<TimeZoneInfo>.Failure(SchedulingLogger.TimeZoneRequired(logger, key));
        }

        try
        {
            return GenericResult<TimeZoneInfo>.Success(TimeZoneInfo.FindSystemTimeZoneById(identifier));
        }
        catch (TimeZoneNotFoundException ex)
        {
            return GenericResult<TimeZoneInfo>.Failure(SchedulingLogger.InvalidTimezoneIdentifierWithException(logger, ex, identifier, ex.Message));
        }
        catch (InvalidTimeZoneException ex)
        {
            return GenericResult<TimeZoneInfo>.Failure(SchedulingLogger.InvalidTimezoneConfiguration(logger, ex.Message, identifier));
        }
    }

    /// <summary>
    /// Gives a trigger's start time in UTC. A start time with no offset is read in the time zone the trigger states, which must exist (FDW-8150, FDW-10370): neither UTC
    /// nor the zone of the host is assumed.
    /// </summary>
    /// <param name="trigger">The trigger.</param>
    /// <param name="startTime">The start time; one of kind Utc or Local is a moment and requires no time zone.</param>
    /// <param name="startTimeKey">The configuration key that holds the start time.</param>
    /// <param name="timeZoneKey">The configuration key that holds the time zone's identifier.</param>
    /// <param name="logger">Records the refusal.</param>
    /// <returns>The start time in UTC, or the failure that says which key is missing or cannot be read.</returns>
    protected static IGenericResult<DateTime> StartTimeInUtc(IGenericTrigger trigger, DateTime startTime, string startTimeKey, string timeZoneKey, ILogger logger)
    {
        if (startTime.Kind != DateTimeKind.Unspecified)
        {
            return GenericResult<DateTime>.Success(startTime.ToUniversalTime());
        }

        var zone = StatedTimeZone(trigger, timeZoneKey, logger);
        if (zone.IsFailure)
        {
            return zone.ToNewResult<DateTime>();
        }

        try
        {
            return GenericResult<DateTime>.Success(TimeZoneInfo.ConvertTimeToUtc(startTime, zone.Value!));
        }
        catch (ArgumentException ex)
        {
            return GenericResult<DateTime>.Failure(SchedulingLogger.InvalidStartTimeWithException(logger, ex, startTimeKey, ex.Message));
        }
    }
}
