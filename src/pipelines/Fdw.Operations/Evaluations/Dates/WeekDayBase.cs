using System;
using Fdw.Collections;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Base class for the options of <see cref="WeekDays"/> (FDW-9500), using the CRTP pattern.</summary>
public abstract class WeekDayBase : TypeOptionBase<WeekDayBase>, IWeekDay
{
    /// <summary>Initializes a new instance of the <see cref="WeekDayBase"/> class.</summary>
    /// <param name="day">The day of the week; its name is the option's name.</param>
    protected WeekDayBase(DayOfWeek day)
        : base(day.ToString(), day.ToString(), $"A window open on {day}.", "WeekDays")
    {
        Day = day;
    }

    /// <inheritdoc/>
    public DayOfWeek Day { get; }
}
