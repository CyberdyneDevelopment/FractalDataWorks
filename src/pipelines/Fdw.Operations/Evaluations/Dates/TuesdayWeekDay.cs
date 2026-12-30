using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Tuesday.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WeekDays), "Tuesday")]
public sealed class TuesdayWeekDay : WeekDayBase
{
    /// <summary>Initializes a new instance of the <see cref="TuesdayWeekDay"/> class.</summary>
    public TuesdayWeekDay()
        : base(DayOfWeek.Tuesday)
    {
    }
}
