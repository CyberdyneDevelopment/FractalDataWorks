using System;
using Fdw.Collections;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>A day of the week a Recurring DateWindow evaluation is open on (FDW-9500).</summary>
public interface IWeekDay : ITypeOption<int, IWeekDay>
{
    /// <summary>Gets the day of the week the option is.</summary>
    DayOfWeek Day { get; }
}
