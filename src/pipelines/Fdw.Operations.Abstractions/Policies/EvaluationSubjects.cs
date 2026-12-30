using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>The subjects an evaluation judges (FDW-9493).</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(EvaluationSubjectBase), typeof(IEvaluationSubjectType), typeof(EvaluationSubjects))]
public abstract partial class EvaluationSubjects : TypeCollectionBase<EvaluationSubjectBase, IEvaluationSubjectType>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
