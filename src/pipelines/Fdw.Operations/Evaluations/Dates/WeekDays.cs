using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>The days of the week a Recurring DateWindow evaluation is open on (FDW-9500).</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(WeekDayBase), typeof(IWeekDay), typeof(WeekDays))]
public abstract partial class WeekDays : TypeCollectionBase<WeekDayBase, IWeekDay>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
