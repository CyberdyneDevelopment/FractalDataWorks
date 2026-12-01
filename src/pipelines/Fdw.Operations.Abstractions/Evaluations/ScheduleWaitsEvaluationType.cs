using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Waiting runs as an evaluation (FDW-3903): the runs of one schedule that are waiting to start, judged each time the queue changes.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationTypes), "ScheduleWaits")]
public sealed class ScheduleWaitsEvaluationType : EvaluationTypeBase
{
    /// <summary>The name of the field this type reports.</summary>
    public const string WaitingRuns = "waitingRuns";

    private static readonly IReadOnlyList<EvaluationField> Reported =
    [
        new EvaluationField(WaitingRuns, typeof(long), "runs", "How many runs are waiting to start: the runs of one schedule that are waiting to start."),
    ];

    /// <summary>Initializes a new instance of the <see cref="ScheduleWaitsEvaluationType"/> class.</summary>
    public ScheduleWaitsEvaluationType()
        : base("ScheduleWaits", "How many runs are waiting to start: the runs of one schedule that are waiting to start.")
    {
    }

    /// <inheritdoc/>
    public override string SubjectKind => "Schedule";

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationField> Fields => Reported;
}
