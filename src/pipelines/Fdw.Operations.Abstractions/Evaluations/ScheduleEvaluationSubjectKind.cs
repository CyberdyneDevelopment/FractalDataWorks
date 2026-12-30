using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Abstractions;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A schedule as the subject of an evaluation; its link table is sched.ScheduleEvaluation.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationSubjectKinds), "Schedule")]
public sealed class ScheduleEvaluationSubjectKind : EvaluationSubjectKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ScheduleEvaluationSubjectKind"/> class.</summary>
    public ScheduleEvaluationSubjectKind()
        : base("Schedule", "A schedule", "sched", "ScheduleEvaluation")
    {
    }

    /// <inheritdoc />
    public override Citation Cites => Citation.EnforcedByDatabase("FK_ScheduleEvaluation_Schedule");
}
