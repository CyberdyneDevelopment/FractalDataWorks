using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>The kinds of subject an evaluation can be attached to (FDW-3936): one link table each, all with the same columns.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(EvaluationSubjectKindBase), typeof(IEvaluationSubjectKind), typeof(EvaluationSubjectKinds))]
public abstract partial class EvaluationSubjectKinds : TypeCollectionBase<EvaluationSubjectKindBase, IEvaluationSubjectKind>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
