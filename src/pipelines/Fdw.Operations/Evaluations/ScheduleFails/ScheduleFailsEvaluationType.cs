using System;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Collections;

namespace Fdw.Operations.Evaluations.ScheduleFails;

/// <summary>The ScheduleFails evaluation type (FDW-9494). How many fires of one schedule in a row failed to start a run.</summary>
[Implementation(typeof(EvaluationTypes), "ScheduleFails")]
public sealed class ScheduleFailsEvaluationType
    : EvaluationTypeOptionBase<ScheduleFireAttempt, FailedFiresEvaluator<ScheduleFailsEvaluationConfiguration>, ScheduleFailsEvaluatorFactory, ScheduleFailsEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="ScheduleFailsEvaluationType"/> class.</summary>
    public ScheduleFailsEvaluationType()
        : base(
            "ScheduleFails",
            "Schedule fails",
            "How many fires of one schedule in a row failed to start a run.",
            judges: ["ScheduleFire"],
            fields: FailedFiresEvaluator<ScheduleFailsEvaluationConfiguration>.Fields,
            configurationFields: [])
    {
    }

    /// <inheritdoc/>
    /// <remarks>Attached at Schedule only.</remarks>
    public override bool CanAttachAt(IEvaluationSubjectKind kind) => string.Equals(kind.Name, "Schedule", StringComparison.Ordinal);
}
