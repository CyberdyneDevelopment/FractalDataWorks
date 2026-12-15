using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Saturday.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WeekDays), "Saturday")]
public sealed class SaturdayWeekDay : WeekDayBase
{
    /// <summary>Initializes a new instance of the <see cref="SaturdayWeekDay"/> class.</summary>
    public SaturdayWeekDay()
        : base(DayOfWeek.Saturday)
    {
    }
}
