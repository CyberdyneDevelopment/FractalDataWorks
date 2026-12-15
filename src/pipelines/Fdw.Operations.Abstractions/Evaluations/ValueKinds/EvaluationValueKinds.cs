using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>The kinds of value a subject reports and an evaluation measures (FDW-9499).</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(EvaluationValueKindBase), typeof(IEvaluationValueKind), typeof(EvaluationValueKinds))]
public abstract partial class EvaluationValueKinds : TypeCollectionBase<EvaluationValueKindBase, IEvaluationValueKind>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
