using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// An observer of FlowStageEnds.feature that passes on when each stage starts and never that one ended (FDW-9639), as an executor that does not tell the
/// end of a stage would: the stage records stay open until the end of the flow.
/// </summary>
internal sealed class StageStartsOnly(IFlowStageObserver observer) : IFlowStageObserver
{
    /// <inheritdoc />
    public Task StageStarting(int stage, CancellationToken cancellationToken = default) => observer.StageStarting(stage, cancellationToken);

    /// <inheritdoc />
    public Task StageEnded(FlowStageEnd end, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
