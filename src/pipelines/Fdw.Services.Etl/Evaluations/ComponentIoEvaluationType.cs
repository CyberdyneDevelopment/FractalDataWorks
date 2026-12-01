using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// The evaluation type of a pipeline component's input and output (FDW-3865): what a component reports when it finishes is the rows that came in, the rows that left,
/// the rows it rejected and how long it ran. A rule of an evaluation of this type is criteria over those four fields and a consequence from the escalation types.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationTypes), "ComponentIo")]
public sealed class ComponentIoEvaluationType : EvaluationTypeBase
{
    /// <summary>The subject kind of a pipeline component.</summary>
    public const string Subject = "Component";

    /// <summary>The name of the rows-in field.</summary>
    public const string RowsIn = "rowsIn";

    /// <summary>The name of the rows-out field.</summary>
    public const string RowsOut = "rowsOut";

    /// <summary>The name of the rejected-rows field.</summary>
    public const string Rejected = "rejected";

    /// <summary>The name of the run-time field.</summary>
    public const string RunTime = "runTime";

    /// <summary>
    /// The code of the failure the component ended with: the first coded failure message of its result, which is the code of what the component called.
    /// Reported only when the component failed with a code (FDW-7477).
    /// </summary>
    public const string ResultCode = "resultCode";

    private static readonly IReadOnlyList<EvaluationField> Reported =
    [
        new EvaluationField(RowsIn, typeof(long), "rows", "The rows that came in on the component's inputs."),
        new EvaluationField(RowsOut, typeof(long), "rows", "The rows that left on the component's outputs, not counting its error outputs."),
        new EvaluationField(Rejected, typeof(long), "rows", "The rows that left through the component's error outputs."),
        new EvaluationField(RunTime, typeof(TimeSpan), "time", "How long the component ran, from its start to its end."),
        new EvaluationField(ResultCode, typeof(string), string.Empty, "The code of the failure the component ended with, from what it called; absent when it succeeded, was cancelled, or its failure carries no code."),
    ];

    /// <summary>Initializes a new instance of the <see cref="ComponentIoEvaluationType"/> class.</summary>
    public ComponentIoEvaluationType()
        : base("ComponentIo", "What a pipeline component took in, passed on, rejected, how long it took and the code it failed with, judged when it finishes.")
    {
    }

    /// <inheritdoc/>
    public override string SubjectKind => Subject;

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationField> Fields => Reported;
}
