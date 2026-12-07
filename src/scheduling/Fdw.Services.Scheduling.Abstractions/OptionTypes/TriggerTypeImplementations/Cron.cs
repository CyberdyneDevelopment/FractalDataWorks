using System;
using System.Diagnostics.CodeAnalysis;
using Cronos;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Conventions;
using Fdw.Results;
using Fdw.Services.Scheduling.Abstractions.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Scheduling.Abstractions.OptionTypes.TriggerTypeImplementations;

/// <summary>
/// Cron trigger type that uses cron expressions for time-based scheduling.
/// </summary>
/// <remarks>
/// <para>
/// The Cron trigger type enables complex time-based scheduling using standard cron expressions
/// with optional timezone support. It supports all standard cron formats including:
/// </para>
/// <list type="bullet">
///   <item><description>Second-precision cron expressions (6 fields)</description></item>
///   <item><description>Minute-precision cron expressions (5 fields)</description></item>
///   <item><description>Extended cron syntax with descriptors like @yearly, @monthly, @daily, @hourly</description></item>
/// </list>
/// <para>
/// The trigger validates cron expressions using the Cronos library and handles timezone
/// conversions for accurate scheduling across different time zones.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Get a cron trigger for daily execution at 9 AM EST
/// var cronConfig = new Dictionary&lt;string, object&gt;
/// {
///     { "CronExpression", "0 9 * * *" },
///     { "TimeZoneId", "America/New_York" }
/// };
/// 
/// // Validate, then ask for the next run time; 'trigger' is an IGenericTrigger whose
/// // Configuration holds cronConfig. A failure means the trigger cannot say, and carries its own code.
/// var cronTrigger = TriggerTypes.Cron;
/// var validationResult = cronTrigger.ValidateTrigger(trigger);
/// var nextRun = cronTrigger.GetNextRunTime(trigger, DateTime.UtcNow);
/// if (nextRun.IsSuccess)
/// {
///     DateTimeOffset nextRunUtc = nextRun.Value;
/// }
/// </code>
/// </example>
[TypeOption(typeof(TriggerTypes), "Cron", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class Cron : TriggerTypeBase
{
    private readonly ILogger<Cron> _logger;
    /// <summary>
    /// Configuration key for the cron expression.
    /// </summary>
    /// <remarks>
    /// The cron expression should be a valid cron format supported by the Cronos library.
    /// Examples: "0 9 * * MON-FRI", "0 0 1 * *", "@daily", "0 */15 * * * *"
    /// </remarks>
    public const string CronExpressionKey = "CronExpression";

    /// <summary>
    /// Configuration key for the timezone identifier.
    /// </summary>
    /// <remarks>
    /// Optional timezone identifier (e.g., "America/New_York", "Europe/London", "UTC").
    /// If not provided, UTC is used. The timezone affects when the cron expression executes
    /// and handles daylight saving time transitions automatically.
    /// </remarks>
    public const string TimeZoneIdKey = "TimeZoneId";

    /// <summary>
    /// Initializes a new instance of the <see cref="Cron"/> class.
    /// </summary>
    /// <param name="logger">Optional logger instance.</param>
    /// <remarks>
    /// Cron triggers require schedule persistence to track next execution times and
    /// do not execute immediately - they wait for their calculated schedule time.
    /// </remarks>
    public Cron(ILogger<Cron>? logger = null) : base("Cron", requiresSchedule: true, isImmediate: false, description: "Time-based scheduling using a cron expression")
    {
        _logger = logger ?? NullLogger<Cron>.Instance;
    }

    /// <summary>
    /// Validates that the trigger configuration contains a valid cron expression and timezone.
    /// </summary>
    /// <param name="trigger">The trigger configuration to validate.</param>
    /// <returns>
    /// A success result if the trigger is valid, or an error result with validation messages if invalid.
    /// </returns>
    /// <remarks>
    /// <para>
    /// This method performs comprehensive validation of the cron trigger configuration:
    /// </para>
    /// <list type="bullet">
    ///   <item><description><strong>Cron expression validation</strong>: Ensures the expression is valid Cronos format</description></item>
    ///   <item><description><strong>Timezone validation</strong>: Verifies timezone ID exists if provided</description></item>
    ///   <item><description><strong>Configuration completeness</strong>: Ensures required parameters are present</description></item>
    /// </list>
    /// <para>
    /// The validation uses the Cronos library to parse the cron expression, ensuring it will work
    /// correctly during execution. Invalid expressions or timezones result in detailed error messages.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Valid cron trigger
    /// var validTrigger = CreateTrigger("0 9 * * MON-FRI", "America/New_York");
    /// var result = cronTrigger.ValidateTrigger(validTrigger);
    /// // result.Success == true
    /// 
    /// // Invalid cron expression
    /// var invalidTrigger = CreateTrigger("invalid cron", "UTC");
    /// var result = cronTrigger.ValidateTrigger(invalidTrigger);
    /// // result.Error == true, result.Messages contains validation errors
    /// 
    /// // Invalid timezone
    /// var badTimezoneTrigger = CreateTrigger("0 9 * * *", "Invalid/Timezone");
    /// var result = cronTrigger.ValidateTrigger(badTimezoneTrigger);
    /// // result.Error == true with timezone validation error
    /// </code>
    /// </example>
    [ConventionOverride(MaxCyclomaticComplexity = 20)]  // Validation logic — cron expression parsing with timezone verification and multiple checks
    public override IGenericResult ValidateTrigger(IGenericTrigger trigger)
    {
        if (trigger?.Configuration == null)
        {
            return GenericResult.Failure(SchedulingLogger.TriggerConfigurationNull(_logger));
        }

        // Validate cron expression is present
        if (!trigger.Configuration.TryGetValue(CronExpressionKey, out var cronExpressionObj) ||
            cronExpressionObj is not string cronExpression ||
            string.IsNullOrWhiteSpace(cronExpression))
        {
            return GenericResult.Failure(SchedulingLogger.CronExpressionRequired(_logger, CronExpressionKey));
        }

        // Validate cron expression format
        try
        {
            CronExpression.Parse(cronExpression);
        }
        catch (CronFormatException ex)
        {
            return GenericResult.Failure(SchedulingLogger.InvalidCronExpressionFormat(_logger, ex.Message, cronExpression));
        }
        catch (ArgumentException ex)
        {
            return GenericResult.Failure(SchedulingLogger.InvalidCronExpression(_logger, ex.Message, cronExpression));
        }

        // The time zone is stated and exists (FDW-8150): nothing assumes UTC.
        var zone = StatedTimeZone(trigger, TimeZoneIdKey, _logger);
        if (zone.IsFailure)
        {
            return zone;
        }

        // Validate that the cron expression will actually fire (not just syntactically valid)
        try
        {
            var cronExpr = CronExpression.Parse(cronExpression);
            var nextOccurrence = cronExpr.GetNextOccurrence(DateTime.UtcNow, zone.Value!);
            if (!nextOccurrence.HasValue)
            {
                return GenericResult.Failure(SchedulingLogger.CronExpressionWillNeverExecute(_logger, cronExpression));
            }
        }
        catch (Exception ex)
        {
            return GenericResult.Failure(SchedulingLogger.CronExpressionValidationFailed(_logger, ex.Message, cronExpression));
        }

        return GenericResult.Success();
    }

    /// <summary>
    /// Calculates the next run time for this cron trigger, returning a structured result.
    /// </summary>
    /// <param name="trigger">The trigger configuration containing the cron expression and optional timezone.</param>
    /// <param name="lastExecution">The timestamp of the last execution, or null if never executed.</param>
    /// <returns>
    /// A success result containing the next execution time in UTC, or a failure result if the
    /// cron expression is invalid or will never execute.
    /// </returns>
    [ConventionOverride(MaxCyclomaticComplexity = 20)]
    public override IGenericResult<DateTimeOffset> GetNextRunTime(IGenericTrigger trigger, DateTime? lastExecution)
    {
        if (trigger?.Configuration == null)
        {
            return GenericResult<DateTimeOffset>.Failure(SchedulingLogger.TriggerConfigurationNull(_logger));
        }

        if (!trigger.Configuration.TryGetValue(CronExpressionKey, out var cronExpressionObj) ||
            cronExpressionObj is not string cronExpression ||
            string.IsNullOrWhiteSpace(cronExpression))
        {
            return GenericResult<DateTimeOffset>.Failure(SchedulingLogger.CronExpressionRequired(_logger, CronExpressionKey));
        }

        var zone = StatedTimeZone(trigger, TimeZoneIdKey, _logger);
        if (zone.IsFailure)
        {
            return zone.ToNewResult<DateTimeOffset>();
        }

        var timeZone = zone.Value!;

        try
        {
            var cronExpr = CronExpression.Parse(cronExpression);

            var referenceTime = DateTime.UtcNow;
            if (lastExecution.HasValue && lastExecution.Value > referenceTime)
            {
                referenceTime = lastExecution.Value;
            }

            var referenceTimeInZone = TimeZoneInfo.ConvertTimeFromUtc(referenceTime, timeZone);
            var nextOccurrence = cronExpr.GetNextOccurrence(referenceTimeInZone, timeZone);

            if (!nextOccurrence.HasValue)
            {
                return GenericResult<DateTimeOffset>.Failure(SchedulingLogger.CronExpressionWillNeverExecute(_logger, cronExpression));
            }

            return GenericResult<DateTimeOffset>.Success(new DateTimeOffset(nextOccurrence.Value.ToUniversalTime(), TimeSpan.Zero));
        }
        catch (CronFormatException ex)
        {
            return GenericResult<DateTimeOffset>.Failure(SchedulingLogger.InvalidCronExpressionFormat(_logger, ex.Message, cronExpression));
        }
        catch (TimeZoneNotFoundException ex)
        {
            return GenericResult<DateTimeOffset>.Failure(SchedulingLogger.InvalidTimezoneIdentifierWithException(_logger, ex, timeZone.Id, ex.Message));
        }
        catch (ArgumentException ex)
        {
            return GenericResult<DateTimeOffset>.Failure(SchedulingLogger.InvalidCronExpression(_logger, ex.Message, cronExpression));
        }
    }
}