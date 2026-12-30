using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.ScheduleFails;

/// <summary>
/// Measures a schedule's fire for ScheduleFails and ServerScheduleFails (FDW-9494): how many fires of the schedule in a row failed to start a run, this one counted. A fire
/// that starts a run counts 0.
/// </summary>
/// <typeparam name="TConfiguration">The type's configuration.</typeparam>
public sealed class FailedFiresEvaluator<TConfiguration> : EvaluatorBase<ScheduleFireAttempt, TConfiguration>
    where TConfiguration : IEvaluationImplementationConfiguration
{
    /// <summary>The name of the field both types measure.</summary>
    public const string ConsecutiveFailures = "consecutiveFailures";

    /// <summary>The fields both types measure.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields =
    [
        new EvaluationField(ConsecutiveFailures, EvaluationValueKinds.ByName("Count"), "fires", "How many fires of the schedule in a row failed to start a run."),
    ];

    /// <summary>Initializes a new instance of the <see cref="FailedFiresEvaluator{TConfiguration}"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger.</param>
    public FailedFiresEvaluator(TConfiguration configuration, ILogger<FailedFiresEvaluator<TConfiguration>> logger)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public override Task<Result<Measurement>> Measure(ScheduleFireAttempt subject, CancellationToken cancellationToken = default)
        => Task.FromResult(Result<Measurement>.Succeeded(
            Measurement.Of(new Dictionary<string, object?>(StringComparer.Ordinal) { [ConsecutiveFailures] = subject.ConsecutiveFailures })));
}
