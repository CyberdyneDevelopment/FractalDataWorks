using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// The kinds of evaluation (FDW-3936). A story that has a subject adds its option here: a pipeline run, a component input and output, a connection, the waiting runs of a
/// schedule, the quality of a data set.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(EvaluationTypeBase), typeof(IEvaluation), typeof(EvaluationTypes))]
public abstract partial class EvaluationTypes : TypeCollectionBase<EvaluationTypeBase, IEvaluation>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
