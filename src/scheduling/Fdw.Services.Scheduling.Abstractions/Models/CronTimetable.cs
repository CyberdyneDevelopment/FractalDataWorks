using System;
using System.Collections.Generic;
using System.Threading;
using Cronos;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Scheduling.Abstractions.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Abstractions.Models;

/// <summary>
/// A cron expression of five fields (minute, hour, day of month, month, day of week) in a time zone.
/// </summary>
/// <remarks>
/// The fields are read as Cronos reads them, so Sunday is 0. A day of the month and a day of the week are never both stated: people read that
/// as "both" or as "either" (FDW-11155).
/// </remarks>
public sealed class CronTimetable
{
    private readonly CronExpression _expression;
    private readonly TimeZoneInfo _zone;

    private CronTimetable(CronExpression expression, TimeZoneInfo zone)
    {
        _expression = expression;
        _zone = zone;
    }

    /// <summary>Reads an expression and its time zone.</summary>
    /// <param name="expression">The five-field expression.</param>
    /// <param name="timeZoneId">The time zone id.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The timetable, or the coded refusal with its reason.</returns>
    [ReturnsResultCodes(20000, 21006, 21014, 21015, 21018, 91010)]
    public static Result<CronTimetable> Parse(string? expression, string? timeZoneId, ILogger logger)
    {
        var log = logger.ForOwner<CronTimetable>();
        if (expression is null || string.IsNullOrWhiteSpace(expression))
        {
            return Failure.From(SchedulingLogger<CronTimetable>.CronExpressionRequired(log, "CronExpression"));
        }

        var zone = ScheduleTimeZone.Require(timeZoneId, logger);
        if (!zone.IsSuccess)
        {
            return zone.PassUp<CronTimetable>();
        }

        if (UnsupportedForm(expression) is { } reason)
        {
            return Failure.From(SchedulingLogger<CronTimetable>.InvalidCronExpression(log, reason, expression));
        }

        CronExpression parsed;
        try
        {
            parsed = CronExpression.Parse(expression);
        }
        catch (CronFormatException ex)
        {
            return Failure.From(SchedulingLogger<CronTimetable>.InvalidCronExpressionFormat(log, ex.Message, expression));
        }

        var timetable = new CronTimetable(parsed, TimeZoneInfo.FindSystemTimeZoneById(timeZoneId!));
        return timetable.NextAfter(DateTimeOffset.UtcNow) is null
            ? Failure.From(SchedulingLogger<CronTimetable>.CronExpressionWillNeverExecute(log, expression))
            : Result<CronTimetable>.Succeeded(timetable);
    }

    /// <summary>The first time strictly after a moment.</summary>
    /// <param name="after">The moment.</param>
    /// <returns>The time in UTC, or <see langword="null"/> when there is none.</returns>
    public DateTimeOffset? NextAfter(DateTimeOffset after) => _expression.GetNextOccurrence(after, _zone)?.ToUniversalTime();

    /// <summary>The times after one moment up to and including another, in order, read as they are asked for.</summary>
    /// <param name="after">The start, which is left out.</param>
    /// <param name="through">The end, which is kept.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The times in UTC.</returns>
    public IEnumerable<DateTimeOffset> Times(DateTimeOffset after, DateTimeOffset through, CancellationToken cancellationToken = default)
    {
        var next = NextAfter(after);
        while (next is { } time && time <= through)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return time;
            next = NextAfter(time);
        }
    }

    private static string? UnsupportedForm(string expression)
    {
        var fields = expression.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length != 5)
        {
            return "state five fields: minute hour day-of-month month day-of-week";
        }

        if (expression.IndexOf('?') >= 0)
        {
            return "'?' is not used; write '*'";
        }

        return string.Equals(fields[2], "*", StringComparison.Ordinal) || string.Equals(fields[4], "*", StringComparison.Ordinal)
            ? null
            : "state the day of the month or the day of the week, and write '*' for the other";
    }
}
