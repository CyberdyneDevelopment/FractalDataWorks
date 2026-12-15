using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations.Waits;

/// <summary>Measures the runs waiting to start where a Waits evaluation is attached (FDW-9495): the subject's count, which the monitor or the gate counted.</summary>
public sealed class WaitsEvaluator : EvaluatorBase<RunQueue, WaitsEvaluationConfiguration>
{
    /// <summary>The name of the field the type measures.</summary>
    public const string WaitingRuns = "waitingRuns";

    /// <summary>The fields the type measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields =
    [
        new EvaluationField(WaitingRuns, EvaluationValueKinds.ByName("Count"), "runs", "How many runs are waiting to start where the evaluation is attached."),
    ];

    /// <summary>Initializes a new instance of the <see cref="WaitsEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger.</param>
    public WaitsEvaluator(WaitsEvaluationConfiguration configuration, ILogger logger)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    public override Task<IGenericResult<Measurement>> Measure(RunQueue subject, CancellationToken cancellationToken = default)
        => Task.FromResult(GenericResult<Measurement>.Success(
            Measurement.Of(new Dictionary<string, object?>(StringComparer.Ordinal) { [WaitingRuns] = subject.WaitingRuns })));
}
