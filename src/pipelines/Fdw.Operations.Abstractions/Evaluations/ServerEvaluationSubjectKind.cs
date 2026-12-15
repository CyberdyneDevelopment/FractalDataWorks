using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Abstractions;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// The server as the subject of an evaluation (FDW-3936): what a host judges about itself, such as the runs waiting on it. It has no domain row, so the SubjectId of its links is
/// the Id of the tenant the evaluation belongs to, and its link table workflow.ServerEvaluation has no foreign key on SubjectId.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationSubjectKinds), "Server")]
public sealed class ServerEvaluationSubjectKind : EvaluationSubjectKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ServerEvaluationSubjectKind"/> class.</summary>
    public ServerEvaluationSubjectKind()
        : base("Server", "The server a host runs on", "workflow", "ServerEvaluation")
    {
    }

    /// <inheritdoc />
    public override Citation Cites => Citation.Uncited("a server is the host a process runs on, not a row of a domain a check can ask");
}
