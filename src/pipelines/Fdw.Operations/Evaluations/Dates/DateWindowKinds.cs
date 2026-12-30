using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>The shape of a DateWindow evaluation's window (FDW-9500): Fixed, from one moment to another, or Recurring, on days of the week between two times.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(DateWindowKindBase), typeof(IDateWindowKind), typeof(DateWindowKinds))]
public abstract partial class DateWindowKinds : TypeCollectionBase<DateWindowKindBase, IDateWindowKind>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
