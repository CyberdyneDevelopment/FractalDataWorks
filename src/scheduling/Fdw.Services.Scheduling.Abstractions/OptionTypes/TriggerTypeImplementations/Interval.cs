using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Conventions;
using Fdw.Results;
using Fdw.Services.Scheduling.Abstractions.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Scheduling.Abstractions.OptionTypes.TriggerTypeImplementations;

/// <summary>
/// Interval trigger type that executes at regular intervals.
/// </summary>
/// <remarks>
/// <para>
/// The Interval trigger type enables regular, recurring execution at specified intervals
/// with an optional start time. It supports:
/// </para>
/// <list type="bullet">
///   <item><description>Fixed intervals in minutes, hours, or days</description></item>
///   <item><description>Optional start time specification</description></item>
///   <item><description>A next run that is always exactly the interval after the last one, whatever the clock in any time zone does</description></item>
/// </list>
/// <para>
/// The trigger calculates the next execution by adding the specified interval to the
/// last execution time (or start time if never executed before), as a length of time in UTC.
/// It reads no time zone, so a daylight saving change neither shifts nor refuses a next run.
/// </para>
/// <para>
/// <see cref="TimeZoneIdKey"/> has no effect on an interval: it is neither read nor checked, and a stored trigger that
/// still carries it keeps working.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Get an interval trigger for every 30 minutes
/// var intervalConfig = new Dictionary&lt;string, object&gt;
/// {
///     { "IntervalMinutes", 30 }
/// };
/// 
/// // With a start time: the first run is one interval after it
/// var intervalConfig = new Dictionary&lt;string, object&gt;
/// {
///     { "IntervalMinutes", 60 },
///     { "StartTime", DateTime.UtcNow.Date.AddHours(9) }
/// };
/// 
/// // Validate, then ask for the next run time; 'trigger' is an IGenericTrigger whose
/// // Configuration holds intervalConfig. A failure means the trigger cannot say, and carries its own code.
/// var intervalTrigger = TriggerTypes.Interval;
/// var validationResult = intervalTrigger.ValidateTrigger(trigger);
/// var nextRun = intervalTrigger.GetNextRunTime(trigger, DateTime.UtcNow);
/// if (nextRun.IsSuccess)
/// {
///     DateTimeOffset nextRunUtc = nextRun.Value;
/// }
/// </code>
/// </example>
[TypeOption(typeof(TriggerTypes), "Interval", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class Interval : TriggerTypeBase
{
    private readonly ILogger<Interval> _logger;
    /// <summary>
    /// Configuration key for the interval in minutes.
    /// </summary>
    /// <remarks>
    /// The interval must be a positive integer representing the number of minutes
    /// between executions. Examples: 15 (every 15 minutes), 60 (hourly), 1440 (daily).
    /// </remarks>
    public const string IntervalMinutesKey = "IntervalMinutes";

    /// <summary>
    /// Configuration key for the optional start time.
    /// </summary>
    /// <remarks>
    /// Optional start time for the first execution. If not provided, the first execution
    /// will be one interval after the trigger is created. Should be a DateTime value. One with no
    /// offset is read in the trigger's time zone (<see cref="TimeZoneIdKey"/>), which it then requires.
    /// </remarks>
    public const string StartTimeKey = "StartTime";

    /// <summary>
    /// Configuration key for the timezone identifier.
    /// </summary>
    /// <remarks>
    /// Read only for a start time that has no offset (FDW-10370). It has no effect on the interval itself: the next run is
    /// the last run (or the start time) plus the minutes in UTC, and without such a start time the identifier is neither read nor checked.
    /// </remarks>
    public const string TimeZoneIdKey = "TimeZoneId";

    /// <summary>
    /// Initializes a new instance of the <see cref="Interval"/> class.
    /// </summary>
    /// <param name="logger">Optional logger instance.</param>
    /// <remarks>
    /// Interval triggers require schedule persistence to track next execution times and
    /// do not execute immediately - they wait for their calculated schedule time.
    /// </remarks>
    public Interval(ILogger<Interval>? logger = null) : base("Interval", requiresSchedule: true, isImmediate: false, description: "Recurring execution at a fixed interval (seconds, minutes, hours, or days)")
    {
        _logger = logger ?? NullLogger<Interval>.Instance;
    }

    /// <summary>
    /// Validates that the trigger configuration contains a valid interval and optional parameters.
    /// </summary>
    /// <param name="trigger">The trigger configuration to validate.</param>
    /// <returns>
    /// A success result if the trigger is valid, or an error result with validation messages if invalid.
    /// </returns>
    /// <remarks>
    /// <para>
    /// This method performs comprehensive validation of the interval trigger configuration:
    /// </para>
    /// <list type="bullet">
    ///   <item><description><strong>Interval validation</strong>: Ensures interval is positive integer</description></item>
    ///   <item><description><strong>Start time validation</strong>: Verifies start time format if provided</description></item>
    ///   <item><description><strong>Configuration completeness</strong>: Ensures required parameters are present</description></item>
    /// </list>
    /// <para>
    /// The validation ensures the interval trigger will work correctly during execution
    /// and provides detailed error messages for any configuration issues.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Valid interval trigger
    /// var validTrigger = CreateTrigger(intervalMinutes: 30);
    /// var result = intervalTrigger.ValidateTrigger(validTrigger);
    /// // result.Success == true
    /// 
    /// // Invalid interval (negative)
    /// var invalidTrigger = CreateTrigger(intervalMinutes: -10);
    /// var result = intervalTrigger.ValidateTrigger(invalidTrigger);
    /// // result.Error == true, result.Messages contains validation errors
    /// </code>
    /// </example>
    [ConventionOverride(MaxCyclomaticComplexity = 15)]  // Validation logic — independent checks for interval and start time
    public override IGenericResult ValidateTrigger(IGenericTrigger trigger)
    {
        if (trigger?.Configuration == null)
        {
            return GenericResult.Failure(SchedulingLogger.TriggerConfigurationNull(_logger));
        }

        // Validate interval is present and positive
        if (!trigger.Configuration.TryGetValue(IntervalMinutesKey, out var intervalObj) ||
            !TryConvertToInt(intervalObj, out var intervalMinutes))
        {
            return GenericResult.Failure(SchedulingLogger.IntervalRequired(_logger, IntervalMinutesKey));
        }

        if (intervalMinutes <= 0)
        {
            return GenericResult.Failure(SchedulingLogger.IntervalMustBePositive(_logger, intervalMinutes));
        }

        // Validate start time if provided
        if (trigger.Configuration.TryGetValue(StartTimeKey, out var startTimeObj) &&
            startTimeObj != null &&
            !TryConvertToDateTime(startTimeObj, out _))
        {
            return GenericResult.Failure(SchedulingLogger.InvalidStartTime(_logger, StartTimeKey));
        }

        return TryConvertToDateTime(startTimeObj, out var startTime)
            && StartTimeInUtc(trigger, startTime, StartTimeKey, TimeZoneIdKey, _logger) is { IsFailure: true } refused
                ? refused
                : GenericResult.Success();
    }

    /// <summary>
    /// Calculates the next run time for this interval trigger, returning a structured result.
    /// </summary>
    /// <param name="trigger">The trigger configuration containing the interval and optional start time.</param>
    /// <param name="lastExecution">The timestamp of the last execution, or null if never executed.</param>
    /// <returns>
    /// A success result containing the next execution time in UTC as (lastExecution ?? startTime ?? now) + interval,
    /// or a failure result if the interval configuration is invalid.
    /// </returns>
    [ConventionOverride(MaxCyclomaticComplexity = 25)]
    public override IGenericResult<DateTimeOffset> GetNextRunTime(IGenericTrigger trigger, DateTime? lastExecution)
    {
        if (trigger?.Configuration == null)
        {
            return GenericResult<DateTimeOffset>.Failure(SchedulingLogger.TriggerConfigurationNull(_logger));
        }

        if (!trigger.Configuration.TryGetValue(IntervalMinutesKey, out var intervalObj) ||
            !TryConvertToInt(intervalObj, out var intervalMinutes))
        {
            return GenericResult<DateTimeOffset>.Failure(SchedulingLogger.IntervalRequired(_logger, IntervalMinutesKey));
        }

        if (intervalMinutes <= 0)
        {
            return GenericResult<DateTimeOffset>.Failure(SchedulingLogger.IntervalMustBePositive(_logger, intervalMinutes));
        }

        DateTime referenceTime;
        if (lastExecution.HasValue)
        {
            referenceTime = lastExecution.Value;
        }
        else if (trigger.Configuration.TryGetValue(StartTimeKey, out var startTimeObj) &&
                 TryConvertToDateTime(startTimeObj, out var startTime))
        {
            var startInUtc = StartTimeInUtc(trigger, startTime, StartTimeKey, TimeZoneIdKey, _logger);
            if (startInUtc.IsFailure)
            {
                return startInUtc.ToNewResult<DateTimeOffset>();
            }

            referenceTime = startInUtc.Value;
        }
        else
        {
            referenceTime = DateTime.UtcNow;
        }

        // An interval is a length of time: the next run is the reference instant plus the minutes, in UTC. No zone is read, so the hour a
        // daylight-saving change skips or repeats cannot move the answer or refuse it (FDW-9026).
        var next = referenceTime.Kind == DateTimeKind.Local
            ? referenceTime.ToUniversalTime()
            : DateTime.SpecifyKind(referenceTime, DateTimeKind.Utc);
        return GenericResult<DateTimeOffset>.Success(new DateTimeOffset(next.AddMinutes(intervalMinutes), TimeSpan.Zero));
    }

    /// <summary>
    /// Attempts to convert an object to an integer.
    /// </summary>
    private static bool TryConvertToInt(object? value, out int result) => TriggerValueShapes.ReadInt(value, out result);

    /// <summary>
    /// Attempts to convert an object to a DateTime.
    /// </summary>
    private static bool TryConvertToDateTime(object? value, out DateTime result) => TriggerValueShapes.ReadDateTime(value, out result);
}