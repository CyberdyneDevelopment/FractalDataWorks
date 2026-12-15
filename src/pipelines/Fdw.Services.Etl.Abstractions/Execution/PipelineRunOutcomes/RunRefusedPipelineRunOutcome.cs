using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>A run refused because its pipeline already has its limit of active runs and its overflow behavior is Refuse.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PipelineRunOutcomes), "RunRefused")]
public sealed class RunRefusedPipelineRunOutcome : PipelineRunOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="RunRefusedPipelineRunOutcome"/> class.</summary>
    public RunRefusedPipelineRunOutcome()
        : base("RunRefused", isCounted: false)
    {
    }

    /// <inheritdoc/>
    public override IExecutionStateType ClosesIn => ExecutionStateTypes.Failed;
}
