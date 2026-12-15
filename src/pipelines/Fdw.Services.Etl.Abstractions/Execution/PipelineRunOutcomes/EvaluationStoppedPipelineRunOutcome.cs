using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>A run a StopRun rule of an evaluation stopped.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PipelineRunOutcomes), "EvaluationStopped")]
public sealed class EvaluationStoppedPipelineRunOutcome : PipelineRunOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationStoppedPipelineRunOutcome"/> class.</summary>
    public EvaluationStoppedPipelineRunOutcome()
        : base("EvaluationStopped", isCounted: false)
    {
    }

    /// <inheritdoc/>
    public override IExecutionStateType ClosesIn => ExecutionStateTypes.Cancelled;
}
