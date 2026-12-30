using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>The runs waiting to start, when a new run asks to be admitted. Its subject record is <see cref="RunQueue"/> (FDW-9499).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationSubjects), "RunQueue")]
public sealed class RunQueueEvaluationSubject : EvaluationSubjectBase
{
    /// <summary>Initializes a new instance of the <see cref="RunQueueEvaluationSubject"/> class.</summary>
    public RunQueueEvaluationSubject()
        : base(
            "RunQueue",
            "The runs waiting to start, when a new run asks to be admitted.",
            carriesRun: false,
            attachesAt: ["Pipeline", "Schedule", "Server"],
            recordType: typeof(RunQueue),
            facts:
            [
        new EvaluationField("waitingRuns", EvaluationValueKinds.ByName("Count"), "runs", "How many runs are waiting to start where the evaluation is attached."),
            ])
    {
    }
}
