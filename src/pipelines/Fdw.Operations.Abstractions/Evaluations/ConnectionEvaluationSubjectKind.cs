using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Abstractions;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A connection as the subject of an evaluation; its link table is conn.ConnectionEvaluation.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationSubjectKinds), "Connection")]
public sealed class ConnectionEvaluationSubjectKind : EvaluationSubjectKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ConnectionEvaluationSubjectKind"/> class.</summary>
    public ConnectionEvaluationSubjectKind()
        : base("Connection", "A connection", "conn", "ConnectionEvaluation")
    {
    }

    /// <inheritdoc />
    public override Citation Cites => Citation.Of("conn.Connection");
}
