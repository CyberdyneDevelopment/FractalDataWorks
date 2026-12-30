using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Sunday.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WeekDays), "Sunday")]
public sealed class SundayWeekDay : WeekDayBase
{
    /// <summary>Initializes a new instance of the <see cref="SundayWeekDay"/> class.</summary>
    public SundayWeekDay()
        : base(DayOfWeek.Sunday)
    {
    }
}
