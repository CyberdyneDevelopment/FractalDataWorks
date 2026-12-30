using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A fire of a schedule, when it starts or fails to start a run. Its subject record is <see cref="ScheduleFireAttempt"/> (FDW-9499).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationSubjects), "ScheduleFire")]
public sealed class ScheduleFireEvaluationSubject : EvaluationSubjectBase
{
    /// <summary>Initializes a new instance of the <see cref="ScheduleFireEvaluationSubject"/> class.</summary>
    public ScheduleFireEvaluationSubject()
        : base(
            "ScheduleFire",
            "A fire of a schedule, when it starts or fails to start a run.",
            carriesRun: false,
            attachesAt: ["Schedule", "Server"],
            recordType: typeof(ScheduleFireAttempt),
            facts:
            [
        new EvaluationField("scheduledAt", EvaluationValueKinds.ByName("Moment"), "time", "When the schedule was due to fire."),
        new EvaluationField("triggeredAt", EvaluationValueKinds.ByName("Moment"), "time", "When the fire was made."),
        new EvaluationField("started", EvaluationValueKinds.ByName("Flag"), "", "Whether the fire started a run."),
        new EvaluationField("consecutiveFailures", EvaluationValueKinds.ByName("Count"), "fires", "How many fires of the schedule in a row failed to start a run, this one counted."),
            ])
    {
    }
}
