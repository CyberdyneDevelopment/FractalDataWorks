using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>A run a person cancelled.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PipelineRunOutcomes), "Cancelled")]
public sealed class CancelledPipelineRunOutcome : PipelineRunOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="CancelledPipelineRunOutcome"/> class.</summary>
    public CancelledPipelineRunOutcome()
        : base("Cancelled", isCounted: false)
    {
    }

    /// <inheritdoc/>
    public override IExecutionStateType ClosesIn => ExecutionStateTypes.Cancelled;
}
