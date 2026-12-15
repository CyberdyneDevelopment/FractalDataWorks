using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>A run whose pipeline is absent. A pipeline that could not be read closes with the read's own code, never with this one.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PipelineRunOutcomes), "PipelineNotFound")]
public sealed class PipelineNotFoundPipelineRunOutcome : PipelineRunOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineNotFoundPipelineRunOutcome"/> class.</summary>
    public PipelineNotFoundPipelineRunOutcome()
        : base("PipelineNotFound", isCounted: false)
    {
    }

    /// <inheritdoc/>
    public override IExecutionStateType ClosesIn => ExecutionStateTypes.Failed;
}
