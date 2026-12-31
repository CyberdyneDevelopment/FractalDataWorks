using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>
/// A window open on each of its days of the week from FromTime to ToTime, on the wall clock of its zone; a ToTime earlier than FromTime crosses midnight, so the occurrence
/// that opens on a day closes on the next. It states no StartsAt or EndsAt.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DateWindowKinds), "Recurring")]
public sealed class RecurringDateWindowKind : DateWindowKindBase
{
    // The day before is looked at first, since an occurrence that crosses midnight opened then; a week on, every stated day has come round once more.
    private const int FirstDay = -1;
    private const int LastDay = 7;

    /// <summary>Initializes a new instance of the <see cref="RecurringDateWindowKind"/> class.</summary>
    public RecurringDateWindowKind()
        : base("Recurring", "A window open on each of its days of the week from one time to another; a ToTime earlier than FromTime crosses midnight.")
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> Faults(DateWindowEvaluationConfiguration window)
    {
        var faults = new List<string>();
        if (window.Days.Count == 0)
        {
            faults.Add("a Recurring window states at least one day");
        }
        else if (window.Days.Select(day => day.Day).Distinct(StringComparer.Ordinal).Count() != window.Days.Count)
        {
            faults.Add("a day is stated more than once");
        }

        if (window.FromTime is not { } from || window.ToTime is not { } to)
        {
            faults.Add("a Recurring window states FromTime and ToTime");
        }
        else if (from == to)
        {
            faults.Add("FromTime and ToTime are the same time");
        }

        if (window.StartsAt is not null || window.EndsAt is not null)
        {
            faults.Add("a Recurring window states no StartsAt or EndsAt");
        }

        return faults;
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(20026)]
    public override Result<DateWindowOccurrence> Locate(DateWindowEvaluationConfiguration window, DateTimeOffset at, TimeZoneInfo zone, ILogger logger)
    {
        if (window is not { FromTime: { } from, ToTime: { } to })
        {
            return Invalid(window, "a Recurring window states FromTime and ToTime", logger);
        }

        var open = WeekDays.All().Where(day => window.Days.Any(stated => string.Equals(stated.Day, day.Name, StringComparison.Ordinal))).Select(day => day.Day).ToHashSet();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);
        for (var offset = FirstDay; offset <= LastDay; offset++)
        {
            var day = today.AddDays(offset);
            if (!open.Contains(day.DayOfWeek))
            {
                continue;
            }

            var occurrence = new DateWindowOccurrence(Wall(day, from, zone), Wall(to > from ? day : day.AddDays(1), to, zone));
            if (occurrence.End > at)
            {
                return Result<DateWindowOccurrence>.Succeeded(occurrence);
            }
        }

        return Invalid(window, "a Recurring window states at least one day", logger);
    }

    /// <inheritdoc/>
    /// <remarks>The days are looked at from today back a week and a day, so an occurrence of every stated day has ended once; the first that ended is the newest.</remarks>
    [ReturnsResultCodes(20026, 91010)]
    public override Result<IReadOnlyList<DateWindowOccurrence>> LastEnded(DateWindowEvaluationConfiguration window, DateTimeOffset at, TimeZoneInfo zone, ILogger logger)
    {
        if (window is not { FromTime: { } from, ToTime: { } to })
        {
            return Invalid(window, "a Recurring window states FromTime and ToTime", logger).PassUp<IReadOnlyList<DateWindowOccurrence>>();
        }

        var open = WeekDays.All().Where(day => window.Days.Any(stated => string.Equals(stated.Day, day.Name, StringComparison.Ordinal))).Select(day => day.Day).ToHashSet();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);
        for (var offset = 0; offset >= -LastDay - 1; offset--)
        {
            var day = today.AddDays(offset);
            if (!open.Contains(day.DayOfWeek))
            {
                continue;
            }

            var occurrence = new DateWindowOccurrence(Wall(day, from, zone), Wall(to > from ? day : day.AddDays(1), to, zone));
            if (occurrence.End <= at)
            {
                return Result<IReadOnlyList<DateWindowOccurrence>>.Succeeded([occurrence]);
            }
        }

        return Invalid(window, "a Recurring window states at least one day", logger).PassUp<IReadOnlyList<DateWindowOccurrence>>();
    }

    // A wall time of the zone as a moment. A time the clocks skip is read at the offset before the change, as TimeZoneInfo gives for it.
    private static DateTimeOffset Wall(DateOnly day, TimeOnly time, TimeZoneInfo zone)
    {
        var wall = day.ToDateTime(time, DateTimeKind.Unspecified);
        return new DateTimeOffset(wall, zone.GetUtcOffset(wall));
    }
}
