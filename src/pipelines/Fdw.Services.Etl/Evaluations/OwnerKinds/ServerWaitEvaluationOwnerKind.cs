using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Etl.Abstractions.Evaluations;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>The server: it is not a pipeline or a schedule, so there is no owner to find.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WaitEvaluationOwnerKinds), "Server")]
public sealed class ServerWaitEvaluationOwnerKind : WaitEvaluationOwnerKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ServerWaitEvaluationOwnerKind"/> class.</summary>
    public ServerWaitEvaluationOwnerKind()
        : base(WaitEvaluationOwners.Server)
    {
    }

    /// <inheritdoc />
    public override bool OwnerExists(string owner, IReadOnlyDictionary<string, WaitEvaluationLayer> pipelines, IReadOnlyDictionary<string, WaitEvaluationLayer> schedules) => true;
}
