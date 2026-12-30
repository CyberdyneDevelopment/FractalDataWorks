using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Etl.Abstractions.Flow;

/// <summary>
/// Told by the executor when a stage is about to start (FDW-2060), so whatever records the run can open the stage's record before any component in it
/// starts, and an action in the stage can be recorded under it; and told when the stage has ended (FDW-9639), so the record is completed then, with the
/// stage's own end, and not at the end of the flow.
/// </summary>
public interface IFlowStageObserver
{
    /// <summary>Notes that a stage is about to start: every component of a lower stage has finished. Told once for each stage that holds a component.</summary>
    /// <param name="stage">The stage number; 0 for the components that have none, which run first.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes when the stage is noted; the stage's components start after it.</returns>
    Task StageStarting(int stage, CancellationToken cancellationToken = default);

    /// <summary>
    /// Notes that a stage has ended: every component of the stage has finished, however it ended. Told once for each stage that holds a component, before
    /// the components of the next stage are released; a stage that was never started is told too, as its components finished without running.
    /// </summary>
    /// <param name="end">The stage, when it ended, what the flow has done so far and how it stands.</param>
    /// <param name="cancellationToken">Ends the wait to note it.</param>
    /// <returns>A task that completes when the end is noted.</returns>
    Task StageEnded(FlowStageEnd end, CancellationToken cancellationToken = default);
}
