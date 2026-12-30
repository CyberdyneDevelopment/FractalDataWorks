using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A run of a pipeline, when it ends. Its subject record is <see cref="PipelineRun"/> (FDW-9499).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationSubjects), "PipelineRun")]
public sealed class PipelineRunEvaluationSubject : EvaluationSubjectBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineRunEvaluationSubject"/> class.</summary>
    public PipelineRunEvaluationSubject()
        : base(
            "PipelineRun",
            "A run of a pipeline, when it ends.",
            carriesRun: true,
            attachesAt: ["Pipeline"],
            recordType: typeof(PipelineRun),
            facts:
            [
        new EvaluationField("outcome", EvaluationValueKinds.ByName("Text"), "", "The status the run ended with, the name of a WorkflowExecutionStatuses option."),
        new EvaluationField("queuedAt", EvaluationValueKinds.ByName("Moment"), "time", "When the run was queued; absent for a run that was never queued."),
        new EvaluationField("startedAt", EvaluationValueKinds.ByName("Moment"), "time", "When the run started; absent for a run that never started."),
        new EvaluationField("completedAt", EvaluationValueKinds.ByName("Moment"), "time", "When the run ended; absent for a run that has not ended."),
        new EvaluationField("runTime", EvaluationValueKinds.ByName("Duration"), "time", "How long the run ran, from its start to its end; absent when the run's records do not hold it."),
        new EvaluationField("recordsExtracted", EvaluationValueKinds.ByName("Count"), "rows", "The rows the run read from its sources; absent when the run's records do not hold it."),
        new EvaluationField("recordsTransformed", EvaluationValueKinds.ByName("Count"), "rows", "The rows the run transformed; absent when the run's records do not hold it."),
        new EvaluationField("recordsLoaded", EvaluationValueKinds.ByName("Count"), "rows", "The rows the run wrote to its destinations; absent when the run's records do not hold it."),
        new EvaluationField("recordsFailed", EvaluationValueKinds.ByName("Count"), "rows", "The rows the run could not load; absent when the run's records do not hold it."),
        new EvaluationField("scheduleName", EvaluationValueKinds.ByName("Text"), "", "The schedule whose fire started the run; empty for a run no schedule started."),
            ])
    {
    }
}
