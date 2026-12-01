using System;
using System.Collections.Generic;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The evaluation a pipeline's runs are judged against (FDW-3864): a rule over how its runs have been ending, such as "consecutiveFailures &gt;= 3 DisablePipeline". The figures are
/// what <see cref="PipelineFailureReporter"/> reports after each real run ends; a failure that is transient (a dependency that could not be reached) is not counted.
/// </summary>
[TypeOption(typeof(EvaluationTypes), "PipelineRun")]
public sealed class PipelineRunEvaluationType : EvaluationTypeBase
{
    /// <summary>The subject kind of a pipeline.</summary>
    public const string Subject = "Pipeline";

    /// <summary>The figure: how many runs in a row failed in a way that counts.</summary>
    public const string ConsecutiveFailures = "consecutiveFailures";

    /// <summary>The figure: the category of the newest counted failure, null when it carried none.</summary>
    public const string LastFailureCategory = "lastFailureCategory";

    /// <summary>The detail: the Id of the connection the newest counted failure came from (<see cref="FailedConnectionValue.Name"/>), absent when it recorded none; a DisableConnection rule reads it.</summary>
    public const string LastFailureConnectionId = FailedConnectionValue.Name;

    /// <summary>The detail: the failures that counted, newest first, as a list a consequence reads; not a figure to judge.</summary>
    public const string Failures = "failures";

    /// <summary>The parameter: the outcomes of a run this evaluation counts as a failure (FDW-4278), a list of execution state names: <see cref="FailedOutcome"/>, <see cref="TimedOutOutcome"/>.</summary>
    public const string CountedOutcomes = "CountedOutcomes";

    /// <summary>The outcome of a run that failed.</summary>
    public const string FailedOutcome = "Failed";

    /// <summary>The outcome of a run that passed its time limit.</summary>
    public const string TimedOutOutcome = "TimedOut";

    private static readonly IReadOnlyList<EvaluationParameterDeclaration> Taken =
    [
        new EvaluationParameterDeclaration(
            CountedOutcomes, typeof(string), true, true,
            "The outcomes of a run this evaluation counts as a failure: Failed, TimedOut. Every evaluation states them; none is assumed."),
    ];

    /// <summary>Initializes a new instance of the <see cref="PipelineRunEvaluationType"/> class.</summary>
    public PipelineRunEvaluationType()
        : base("PipelineRun", "How a pipeline's runs have been ending: the failures in a row that count.")
    {
    }

    /// <inheritdoc />
    public override string SubjectKind => Subject;

    /// <inheritdoc />
    public override IReadOnlyList<EvaluationParameterDeclaration> Parameters => Taken;

    /// <inheritdoc />
    public override IReadOnlyList<EvaluationField> Fields { get; } =
    [
        new EvaluationField(ConsecutiveFailures, typeof(int), "runs", "How many runs in a row failed for a reason other than an unreachable dependency; a success ends the count."),
        new EvaluationField(LastFailureCategory, typeof(string), string.Empty, "The category of the newest counted failure; absent when it carried none."),
        new EvaluationField(Failures, typeof(string), string.Empty, "The failures that counted, newest first, for a consequence to name."),
        new EvaluationField(LastFailureConnectionId, typeof(string), string.Empty, "The Id of the connection the newest counted failure came from; absent when it recorded none. A DisableConnection rule disables this connection."),
    ];
}
