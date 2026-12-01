using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Waiting runs as an evaluation (FDW-3903): the runs of one pipeline that are waiting to start, judged each time the queue changes.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationTypes), "PipelineWaits")]
public sealed class PipelineWaitsEvaluationType : EvaluationTypeBase
{
    /// <summary>The name of the field this type reports.</summary>
    public const string WaitingRuns = "waitingRuns";

    private static readonly IReadOnlyList<EvaluationField> Reported =
    [
        new EvaluationField(WaitingRuns, typeof(long), "runs", "How many runs are waiting to start: the runs of one pipeline that are waiting to start."),
    ];

    /// <summary>Initializes a new instance of the <see cref="PipelineWaitsEvaluationType"/> class.</summary>
    public PipelineWaitsEvaluationType()
        : base("PipelineWaits", "How many runs are waiting to start: the runs of one pipeline that are waiting to start.")
    {
    }

    /// <inheritdoc/>
    public override string SubjectKind => "Pipeline";

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationField> Fields => Reported;
}
