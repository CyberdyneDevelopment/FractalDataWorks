using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>A run that failed for a reason other than an unreachable dependency. A PipelineRun evaluation may count it; no run is closed with it.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PipelineRunOutcomes), "Failed")]
public sealed class FailedPipelineRunOutcome : PipelineRunOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="FailedPipelineRunOutcome"/> class.</summary>
    public FailedPipelineRunOutcome()
        : base("Failed", isCounted: true)
    {
    }

    /// <inheritdoc/>
    public override IExecutionStateType ClosesIn => ExecutionStateTypes.Failed;
}
