using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Where the moment of what is judged falls against a Date evaluation's moment (FDW-9500): Before, On or After, at the evaluation's granularity.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(DateRelationBase), typeof(IDateRelation), typeof(DateRelations))]
public abstract partial class DateRelations : TypeCollectionBase<DateRelationBase, IDateRelation>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
