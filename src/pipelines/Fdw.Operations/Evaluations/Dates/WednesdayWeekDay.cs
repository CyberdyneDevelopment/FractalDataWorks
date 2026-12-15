using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Wednesday.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WeekDays), "Wednesday")]
public sealed class WednesdayWeekDay : WeekDayBase
{
    /// <summary>Initializes a new instance of the <see cref="WednesdayWeekDay"/> class.</summary>
    public WednesdayWeekDay()
        : base(DayOfWeek.Wednesday)
    {
    }
}
