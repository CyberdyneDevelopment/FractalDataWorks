using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Fdw.Collections.Attributes;
using Fdw.Conventions;
using Fdw.Results;
using Fdw.Services.Scheduling.Abstractions.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Scheduling.Abstractions.OptionTypes.TriggerTypeImplementations;

/// <summary>
/// Once trigger type that executes at a specific date and time only once.
/// </summary>
/// <remarks>
/// <para>
/// The Once trigger type enables one-time execution at a specified date and time
/// with optional timezone support. It supports:
/// </para>
/// <list type="bullet">
///   <item><description>Specific execution time specification</description></item>
///   <item><description>Timezone-aware scheduling for accurate execution</description></item>
///   <item><description>Automatic handling of daylight saving time</description></item>
///   <item><description>One-time execution guarantee (never executes twice)</description></item>
/// </list>
/// <para>
/// The trigger calculates the next execution as the specified start time only if
/// it has never executed before. Once executed, it returns null for all future
/// next execution calculations.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Get a once trigger for a specific time
/// var onceConfig = new Dictionary&lt;string, object&gt;
/// {
///     { "StartTime", new DateTime(2024, 12, 31, 23, 59, 0) }
/// };
/// 
/// // With timezone specification
/// var onceConfig = new Dictionary&lt;string, object&gt;
/// {
///     { "StartTime", new DateTime(2024, 1, 1, 9, 0, 0) },
///     { "TimeZoneId", "America/New_York" }
/// };
/// 
/// // Validate, then ask for the next run time (null: it has not run); 'trigger' is an IGenericTrigger
/// // whose Configuration holds onceConfig. A failure means the trigger cannot say, and carries its own code.
/// var onceTrigger = TriggerTypes.Once;
/// var validationResult = onceTrigger.ValidateTrigger(trigger);
/// var nextRun = onceTrigger.GetNextRunTime(trigger, null);
/// if (nextRun.IsSuccess)
/// {
///     DateTimeOffset nextRunUtc = nextRun.Value;
/// }
/// </code>
/// </example>
[TypeOption(typeof(TriggerTypes), "Once", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class Once : TriggerTypeBase
{
    private readonly ILogger<Once> _logger;
    /// <summary>
    /// Configuration key for the start time when the trigger should execute.
    /// </summary>
    /// <remarks>
    /// The start time specifies when the one-time execution should occur.
    /// Should be a DateTime value. If not provided, the trigger executes immediately when created.
    /// </remarks>
    public const string StartTimeKey = "StartTime";

    /// <summary>
    /// Configuration key for the timezone identifier.
    /// </summary>
    /// <remarks>
    /// Optional timezone identifier (e.g., "America/New_York", "Europe/London", "UTC").
    /// If not provided, UTC is used. The timezone affects when the start time is interpreted
    /// and handles daylight saving time automatically.
    /// </remarks>
    public const string TimeZoneIdKey = "TimeZoneId";

    /// <summary>
    /// Initializes a new instance of the <see cref="Once"/> class.
    /// </summary>
    /// <param name="logger">Optional logger instance.</param>
    /// <remarks>
    /// Once triggers do not require schedule persistence as they execute only once and
    /// do not execute immediately - they wait for their specified execution time.
    /// </remarks>
    public Once(ILogger<Once>? logger = null) : base("Once", requiresSchedule: false, isImmediate: false, description: "Single execution at a specific date and time")
    {
        _logger = logger ?? NullLogger<Once>.Instance;
    }

    /// <summary>
    /// Validates that the trigger configuration contains valid parameters.
    /// </summary>
    /// <param name="trigger">The trigger configuration to validate.</param>
    /// <returns>
    /// A success result if the trigger is valid, or an error result with validation messages if invalid.
    /// </returns>
    /// <remarks>
    /// <para>
    /// This method performs comprehensive validation of the once trigger configuration:
    /// </para>
    /// <list type="bullet">
    ///   <item><description><strong>Start time validation</strong>: Verifies start time format if provided</description></item>
    ///   <item><description><strong>Timezone validation</strong>: Verifies timezone ID exists if provided</description></item>
    ///   <item><description><strong>Future time validation</strong>: Warns if start time is in the past</description></item>
    /// </list>
    /// <para>
    /// The validation is lenient for once triggers since they may be created for immediate
    /// execution or future execution, and past times are converted to immediate execution.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Valid once trigger with future time
    /// var validTrigger = CreateTrigger(startTime: DateTime.UtcNow.AddHours(1));
    /// var result = onceTrigger.ValidateTrigger(validTrigger);
    /// // result.Success == true
    /// 
    /// // Valid trigger without start time (immediate execution)
    /// var immediateTrigger = CreateTrigger();
    /// var result = onceTrigger.ValidateTrigger(immediateTrigger);
    /// // result.Success == true
    /// 
    /// // Invalid timezone
    /// var badTimezoneTrigger = CreateTrigger(startTime: futureTime, timezone: "Invalid/Timezone");
    /// var result = onceTrigger.ValidateTrigger(badTimezoneTrigger);
    /// // result.Error == true with timezone validation error
    /// </code>
    /// </example>
    [ConventionOverride(MaxCyclomaticComplexity = 25)]  // Validation logic — start time validation with timezone conversion and multiple checks
    public override IGenericResult ValidateTrigger(IGenericTrigger trigger)
    {
        if (trigger?.Configuration == null)
        {
            return GenericResult.Failure(SchedulingLogger.TriggerConfigurationNull(_logger));
        }

        // Validate start time if provided
        if (trigger.Configuration.TryGetValue(StartTimeKey, out var startTimeObj) &&
            startTimeObj != null &&
            !TryConvertToDateTime(startTimeObj, out var startTime))
        {
            return GenericResult.Failure(SchedulingLogger.InvalidStartTime(_logger, StartTimeKey));
        }

        // Validate timezone if provided
        if (trigger.Configuration.TryGetValue(TimeZoneIdKey, out var timeZoneObj) &&
            timeZoneObj is string timeZoneId &&
            !string.IsNullOrWhiteSpace(timeZoneId))
        {
            try
            {
                TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            }
            catch (TimeZoneNotFoundException ex)
            {
                return GenericResult.Failure(SchedulingLogger.InvalidTimezoneIdentifierWithException(_logger, ex, timeZoneId, ex.Message));
            }
            catch (InvalidTimeZoneException ex)
            {
                return GenericResult.Failure(SchedulingLogger.InvalidTimezoneConfiguration(_logger, ex.Message, timeZoneId));
            }
        }

        // Additional validation: Check if start time is reasonable if provided
        if (trigger.Configuration.TryGetValue(StartTimeKey, out var startTimeCheck) &&
            TryConvertToDateTime(startTimeCheck, out var checkStartTime))
        {
            // A start time that is not stated in UTC is read in the trigger's own time zone, which it must state (FDW-8150): nothing assumes UTC.
            var checkedStart = StartTimeInUtc(trigger, checkStartTime);
            if (checkedStart.IsFailure)
            {
                return checkedStart;
            }

            // Check if start time is too far in the past (more than 1 day)
            if (checkedStart.Value < DateTime.UtcNow.AddDays(-1))
            {
                return GenericResult.Failure(SchedulingLogger.StartTimeTooFarInPast(_logger, checkedStart.Value.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)));
            }
        }

        return GenericResult.Success();
    }

    // A start time stated in UTC needs no time zone; any other is read in the trigger's own, which it must state and which must exist (FDW-8150).
    private IGenericResult<DateTime> StartTimeInUtc(IGenericTrigger trigger, DateTime startTime)
    {
        if (startTime.Kind == DateTimeKind.Utc)
        {
            return GenericResult<DateTime>.Success(startTime);
        }

        var zone = StatedTimeZone(trigger, TimeZoneIdKey, _logger);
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
            return GenericResult<DateTime>.Failure(SchedulingLogger.InvalidStartTimeWithException(_logger, ex, StartTimeKey, ex.Message));
        }
    }

    /// <summary>
    /// Calculates the next run time for this once trigger, returning a structured result.
    /// </summary>
    /// <param name="trigger">The trigger configuration containing the start time.</param>
    /// <param name="lastExecution">The timestamp of the last execution, or null if never executed.</param>
    /// <returns>
    /// A success result containing the configured execution time in UTC if never executed before,
    /// or a failure result if the trigger has already executed or configuration is invalid.
    /// </returns>
    [ConventionOverride(MaxCyclomaticComplexity = 20)]
    public override IGenericResult<DateTimeOffset> GetNextRunTime(IGenericTrigger trigger, DateTime? lastExecution)
    {
        if (trigger?.Configuration == null)
        {
            return GenericResult<DateTimeOffset>.Failure(SchedulingLogger.TriggerConfigurationNull(_logger));
        }

        if (lastExecution.HasValue)
        {
            return GenericResult<DateTimeOffset>.Failure(SchedulingLogger.OnceTriggerAlreadyRan(_logger,
                lastExecution.Value.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));
        }

        try
        {
            DateTime startTime;
            if (trigger.Configuration.TryGetValue(StartTimeKey, out var startTimeObj) &&
                TryConvertToDateTime(startTimeObj, out var configuredStartTime))
            {
                var configuredUtc = StartTimeInUtc(trigger, configuredStartTime);
                if (configuredUtc.IsFailure)
                {
                    return configuredUtc.ToNewResult<DateTimeOffset>();
                }

                startTime = configuredUtc.Value;
            }
            else
            {
                startTime = DateTime.UtcNow;
            }

            var nextUtc = startTime > DateTime.UtcNow ? startTime : DateTime.UtcNow;
            return GenericResult<DateTimeOffset>.Success(new DateTimeOffset(nextUtc, TimeSpan.Zero));
        }
        catch (ArgumentException ex)
        {
            return GenericResult<DateTimeOffset>.Failure(SchedulingLogger.InvalidStartTimeWithException(_logger, ex, StartTimeKey, ex.Message));
        }
    }

    /// <summary>
    /// Attempts to convert an object to a DateTime.
    /// </summary>
    private static bool TryConvertToDateTime(object? value, out DateTime result) => TriggerValueShapes.ReadDateTime(value, out result);
}