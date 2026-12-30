using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>A run its time limit stopped. A PipelineRun evaluation may count it.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PipelineRunOutcomes), "TimedOut")]
public sealed class TimedOutPipelineRunOutcome : PipelineRunOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="TimedOutPipelineRunOutcome"/> class.</summary>
    public TimedOutPipelineRunOutcome()
        : base("TimedOut", isCounted: true)
    {
    }

    /// <inheritdoc/>
    public override IExecutionStateType ClosesIn => ExecutionStateTypes.TimedOut;
}
