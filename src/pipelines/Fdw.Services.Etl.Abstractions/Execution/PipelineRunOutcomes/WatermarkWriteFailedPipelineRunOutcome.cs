using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>A run that ran but whose watermark could not be recorded.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PipelineRunOutcomes), "WatermarkWriteFailed")]
public sealed class WatermarkWriteFailedPipelineRunOutcome : PipelineRunOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="WatermarkWriteFailedPipelineRunOutcome"/> class.</summary>
    public WatermarkWriteFailedPipelineRunOutcome()
        : base("WatermarkWriteFailed", isCounted: false)
    {
    }

    /// <inheritdoc/>
    public override IExecutionStateType ClosesIn => ExecutionStateTypes.Failed;
}
