using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Waiting runs as an evaluation (FDW-3903): all the runs waiting to start on the server, judged each time the queue changes.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationTypes), "ServerWaits")]
public sealed class ServerWaitsEvaluationType : EvaluationTypeBase
{
    /// <summary>The name of the field this type reports.</summary>
    public const string WaitingRuns = "waitingRuns";

    private static readonly IReadOnlyList<EvaluationField> Reported =
    [
        new EvaluationField(WaitingRuns, typeof(long), "runs", "How many runs are waiting to start: all the runs waiting to start on the server."),
    ];

    /// <summary>Initializes a new instance of the <see cref="ServerWaitsEvaluationType"/> class.</summary>
    public ServerWaitsEvaluationType()
        : base("ServerWaits", "How many runs are waiting to start: all the runs waiting to start on the server.")
    {
    }

    /// <inheritdoc/>
    public override string SubjectKind => "Server";

    /// <inheritdoc/>
    public override IReadOnlyList<EvaluationField> Fields => Reported;
}
