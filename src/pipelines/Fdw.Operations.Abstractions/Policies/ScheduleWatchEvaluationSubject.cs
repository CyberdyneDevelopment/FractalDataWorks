using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A schedule watched between its fires. Its subject record is <see cref="ScheduleWatch"/> (FDW-9499).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationSubjects), "ScheduleWatch")]
public sealed class ScheduleWatchEvaluationSubject : EvaluationSubjectBase
{
    /// <summary>Initializes a new instance of the <see cref="ScheduleWatchEvaluationSubject"/> class.</summary>
    public ScheduleWatchEvaluationSubject()
        : base(
            "ScheduleWatch",
            "A schedule watched between its fires.",
            carriesRun: false,
            attachesAt: ["Schedule"],
            recordType: typeof(ScheduleWatch),
            facts:
            [
        new EvaluationField("nextFireAt", EvaluationValueKinds.ByName("Moment"), "time", "When the schedule fires next; absent when it fires no more."),
        new EvaluationField("lastFireAt", EvaluationValueKinds.ByName("Moment"), "time", "When the schedule last fired; absent when it has never fired."),
        new EvaluationField("firesMissed", EvaluationValueKinds.ByName("Count"), "fires", "How many fires were due and not seen."),
            ])
    {
    }
}
