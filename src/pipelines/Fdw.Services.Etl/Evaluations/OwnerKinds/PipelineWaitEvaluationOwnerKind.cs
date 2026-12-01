using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Etl.Abstractions.Evaluations;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>A pipeline: it has to exist.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WaitEvaluationOwnerKinds), "Pipeline")]
public sealed class PipelineWaitEvaluationOwnerKind : WaitEvaluationOwnerKindBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineWaitEvaluationOwnerKind"/> class.</summary>
    public PipelineWaitEvaluationOwnerKind()
        : base(WaitEvaluationOwners.Pipeline)
    {
    }

    /// <inheritdoc />
    public override bool OwnerExists(string owner, IReadOnlyDictionary<string, WaitEvaluationLayer> pipelines, IReadOnlyDictionary<string, WaitEvaluationLayer> schedules) => pipelines.ContainsKey(owner);
}
