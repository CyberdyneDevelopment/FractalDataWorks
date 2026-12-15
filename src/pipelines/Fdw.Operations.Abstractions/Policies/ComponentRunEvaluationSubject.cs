using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A component of a pipeline run, when it ends. Its subject record is <see cref="ComponentRun"/> (FDW-9499).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationSubjects), "ComponentRun")]
public sealed class ComponentRunEvaluationSubject : EvaluationSubjectBase
{
    /// <summary>Initializes a new instance of the <see cref="ComponentRunEvaluationSubject"/> class.</summary>
    public ComponentRunEvaluationSubject()
        : base(
            "ComponentRun",
            "A component of a pipeline run, when it ends.",
            carriesRun: true,
            attachesAt: ["Component"],
            recordType: typeof(ComponentRun),
            facts:
            [
        new EvaluationField("rowsIn", EvaluationValueKinds.ByName("Count"), "rows", "The rows that came in on the component's inputs."),
        new EvaluationField("rowsOut", EvaluationValueKinds.ByName("Count"), "rows", "The rows that left on the component's outputs, not counting its error outputs."),
        new EvaluationField("rejected", EvaluationValueKinds.ByName("Count"), "rows", "The rows that left through the component's error outputs."),
        new EvaluationField("runTime", EvaluationValueKinds.ByName("Duration"), "time", "How long the component ran, from its start to its end; absent when the executor did not say."),
        new EvaluationField("resultCode", EvaluationValueKinds.ByName("Text"), "", "The code of the failure the component ended with, from what it called; absent when it succeeded, was cancelled, or its failure carries no code."),
            ])
    {
    }
}
