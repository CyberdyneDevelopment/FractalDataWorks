using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Thursday.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WeekDays), "Thursday")]
public sealed class ThursdayWeekDay : WeekDayBase
{
    /// <summary>Initializes a new instance of the <see cref="ThursdayWeekDay"/> class.</summary>
    public ThursdayWeekDay()
        : base(DayOfWeek.Thursday)
    {
    }
}
