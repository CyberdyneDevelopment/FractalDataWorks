using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Policies;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>A pipeline watched between its runs: its Job items, whose run times are judged. A run is not due at a set time, so only a window says one is missing.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ExecutionWatches), "PipelineWatch")]
public sealed class PipelineRunWatch : ExecutionWatchBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineRunWatch"/> class.</summary>
    public PipelineRunWatch()
        : base("PipelineWatch", "A pipeline's runs: late to start, past their expected run time, or none in a window.", "Job", judgesRunTime: true)
    {
    }

    /// <inheritdoc/>
    public override DateTimeOffset? DueAt(IEvaluationSubject subject) => null;

    /// <inheritdoc/>
    /// <remarks>A run is not due at a set time: it waits from when it was queued.</remarks>
    public override DateTimeOffset? WaitedFrom(IExecutionItem item) => item.CreatedAt;
}
