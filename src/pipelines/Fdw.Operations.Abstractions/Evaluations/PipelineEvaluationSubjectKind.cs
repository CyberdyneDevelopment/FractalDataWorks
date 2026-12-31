using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Abstractions;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A pipeline as the subject of an evaluation; its link table is pipe.PipelineEvaluation.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationSubjectKinds), "Pipeline")]
public sealed class PipelineEvaluationSubjectKind : EvaluationSubjectKindBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineEvaluationSubjectKind"/> class.</summary>
    public PipelineEvaluationSubjectKind()
        : base("Pipeline", "A pipeline", "pipe", "PipelineEvaluation")
    {
    }

    /// <inheritdoc />
    public override Citation Cites => Citation.EnforcedByDatabase("FK_PipelineEvaluation_Pipeline");

    /// <inheritdoc />
    public override bool ChangeTakesARight => true;
}
