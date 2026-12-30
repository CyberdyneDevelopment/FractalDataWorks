using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Monday.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WeekDays), "Monday")]
public sealed class MondayWeekDay : WeekDayBase
{
    /// <summary>Initializes a new instance of the <see cref="MondayWeekDay"/> class.</summary>
    public MondayWeekDay()
        : base(DayOfWeek.Monday)
    {
    }
}
