using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations.ComponentIo;

/// <summary>
/// Measures a component of a run for ComponentIo (FDW-9496): what it took in, passed on and rejected, how long it ran and the code it failed with. A fact the run did not
/// report (a run time the executor did not say, the code of a component that did not fail) is left out, so a rule on it is not measured rather than judged on a stand-in.
/// </summary>
public sealed class ComponentIoEvaluator : EvaluatorBase<ComponentRun, ComponentIoEvaluationConfiguration>
{
    /// <summary>The rows that came in on the component's inputs.</summary>
    public const string RowsIn = "rowsIn";

    /// <summary>The rows that left on the component's outputs, not counting its error outputs.</summary>
    public const string RowsOut = "rowsOut";

    /// <summary>The rows that left through the component's error outputs.</summary>
    public const string Rejected = "rejected";

    /// <summary>How long the component ran.</summary>
    public const string RunTime = "runTime";

    /// <summary>The code of the failure the component ended with.</summary>
    public const string ResultCode = "resultCode";

    /// <summary>The fields the type measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields =
    [
        new EvaluationField(RowsIn, EvaluationValueKinds.ByName("Count"), "rows", "The rows that came in on the component's inputs."),
        new EvaluationField(RowsOut, EvaluationValueKinds.ByName("Count"), "rows", "The rows that left on the component's outputs, not counting its error outputs."),
        new EvaluationField(Rejected, EvaluationValueKinds.ByName("Count"), "rows", "The rows that left through the component's error outputs."),
        new EvaluationField(RunTime, EvaluationValueKinds.ByName("Duration"), "time", "How long the component ran, from its start to its end."),
        new EvaluationField(ResultCode, EvaluationValueKinds.ByName("Text"), string.Empty, "The code of the failure the component ended with, from what it called; absent when it succeeded, was cancelled, or its failure carries no code."),
    ];

    /// <summary>Initializes a new instance of the <see cref="ComponentIoEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger.</param>
    public ComponentIoEvaluator(ComponentIoEvaluationConfiguration configuration, ILogger<ComponentIoEvaluator> logger)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public override Task<Result<Measurement>> Measure(ComponentRun subject, CancellationToken cancellationToken = default)
        => Task.FromResult(Result<Measurement>.Succeeded(Measurement.Of(Reported(subject))));

    /// <summary>The facts of the component the run reported: every fact of the subject that holds a value.</summary>
    /// <param name="subject">The component of the run.</param>
    /// <returns>The facts, by the names the type measures.</returns>
    public static IReadOnlyDictionary<string, object?> Reported(ComponentRun subject)
        => subject.Facts.Where(fact => fact.Value is not null).ToDictionary(fact => fact.Key, fact => fact.Value, StringComparer.Ordinal);
}
