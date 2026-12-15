using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Flow;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>An executor of FlowStageEnds.feature that runs the real <see cref="FlowExecutor"/> and tells the stages' observer only when a stage starts (FDW-9639).</summary>
internal sealed class StageStartsOnlyExecutor : IFlowExecutor
{
    private readonly FlowExecutor _executor = new();

    /// <inheritdoc />
    public Task<IGenericResult<FlowRunReport>> Run(FlowGraph graph, FlowRunOptions options, CancellationToken cancellationToken = default)
        => _executor.Run(graph, StartsOnly(options), cancellationToken);

    /// <inheritdoc />
    public Task<FlowRunOutcome> Execute(FlowGraph graph, FlowRunOptions options, CancellationToken cancellationToken = default)
        => _executor.Execute(graph, StartsOnly(options), cancellationToken);

    private static FlowRunOptions StartsOnly(FlowRunOptions options) => options.WithStages(options.Stages is { } stages ? new StageStartsOnly(stages) : null);
}
