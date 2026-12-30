using Fdw.Collections;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Evaluations;

namespace Fdw.Services.Etl.Evaluations.Waits;

/// <summary>
/// The Waits evaluation type (FDW-9495): how many runs are waiting to start where the evaluation is attached. It takes the place of the 1.8.0 types PipelineWaits,
/// ScheduleWaits and ServerWaits: it judges the RunQueue subject and attaches wherever that subject does (a pipeline, a schedule or the tenant's Server).
/// </summary>
[Implementation(typeof(EvaluationTypes), "Waits")]
public sealed class WaitsEvaluationType : EvaluationTypeOptionBase<RunQueue, WaitsEvaluator, WaitsEvaluatorFactory, WaitsEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WaitsEvaluationType"/> class.</summary>
    public WaitsEvaluationType()
        : base(
            "Waits",
            "Waiting runs",
            "How many runs are waiting to start where the evaluation is attached: the runs of a pipeline, of a schedule, or of the server.",
            judges: ["RunQueue"],
            fields: WaitsEvaluator.Fields,
            configurationFields: [])
    {
    }
}
