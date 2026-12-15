using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>The unit a Date evaluation compares two moments at (FDW-9500): Instant, Minute, Hour or Day, each read as wall time in the evaluation's time zone.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(DateGranularityBase), typeof(IDateGranularity), typeof(DateGranularities))]
public abstract partial class DateGranularities : TypeCollectionBase<DateGranularityBase, IDateGranularity>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
