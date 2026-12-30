using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A pipeline watched between its runs. Its subject record is <see cref="PipelineWatch"/> (FDW-9499).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationSubjects), "PipelineWatch")]
public sealed class PipelineWatchEvaluationSubject : EvaluationSubjectBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineWatchEvaluationSubject"/> class.</summary>
    public PipelineWatchEvaluationSubject()
        : base(
            "PipelineWatch",
            "A pipeline watched between its runs.",
            carriesRun: false,
            attachesAt: ["Pipeline"],
            recordType: typeof(PipelineWatch),
            facts:
            [
        new EvaluationField("lastRunAt", EvaluationValueKinds.ByName("Moment"), "time", "When the newest run of the pipeline started; absent when it has never run."),
        new EvaluationField("runningRuns", EvaluationValueKinds.ByName("Count"), "runs", "How many runs of the pipeline are running."),
        new EvaluationField("longestRunning", EvaluationValueKinds.ByName("Duration"), "time", "How long the run that has run longest has run; zero when none is running."),
        new EvaluationField("queuedRuns", EvaluationValueKinds.ByName("Count"), "runs", "How many runs of the pipeline are waiting to start."),
        new EvaluationField("longestQueued", EvaluationValueKinds.ByName("Duration"), "time", "How long the run that has waited longest has waited; zero when none is waiting."),
            ])
    {
    }
}
