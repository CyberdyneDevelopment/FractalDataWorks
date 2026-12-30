using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Friday.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WeekDays), "Friday")]
public sealed class FridayWeekDay : WeekDayBase
{
    /// <summary>Initializes a new instance of the <see cref="FridayWeekDay"/> class.</summary>
    public FridayWeekDay()
        : base(DayOfWeek.Friday)
    {
    }
}
