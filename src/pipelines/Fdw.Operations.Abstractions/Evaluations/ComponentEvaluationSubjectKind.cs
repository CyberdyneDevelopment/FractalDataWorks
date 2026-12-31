using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Abstractions;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A component of a pipeline graph as the subject of an evaluation; its link table is pipe.PipelineComponentEvaluation.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationSubjectKinds), "Component")]
public sealed class ComponentEvaluationSubjectKind : EvaluationSubjectKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ComponentEvaluationSubjectKind"/> class.</summary>
    public ComponentEvaluationSubjectKind()
        : base("Component", "A component of a pipeline graph", "pipe", "PipelineComponentEvaluation")
    {
    }

    /// <inheritdoc />
    public override Citation Cites => Citation.Uncited("a component is a node of a pipeline graph, not a row of a domain a check can ask");

    /// <inheritdoc />
    public override bool ChangeTakesARight => true;
}
