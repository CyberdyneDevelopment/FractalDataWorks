using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Flow;

/// <summary>
/// Tells the observer of a flow's stages when each stage has ended (FDW-9639): the last of the stage's components to finish tells it, before the components
/// of the next stage are released, with the stage's own end, what the flow has done so far and how it stands.
/// </summary>
internal sealed class FlowStageEnds
{
    private readonly IFlowStageObserver? _observer;
    private readonly FlowRun _run;
    private readonly Stopwatch _stopwatch;
    private readonly CancellationToken _caller;
    private readonly ConcurrentQueue<FlowComponentReport> _finished = new();

    // How many components of each stage number have not finished yet.
    private readonly Dictionary<int, StrongBox<int>> _left;

    /// <summary>Initializes a new instance of the <see cref="FlowStageEnds"/> class.</summary>
    /// <param name="graph">The graph the run wired.</param>
    /// <param name="observer">What is told; none when nothing records the run by stage.</param>
    /// <param name="run">The run.</param>
    /// <param name="stopwatch">Times the run.</param>
    /// <param name="caller">The caller's token: a run the caller cancelled names no failed component (FDW-3784).</param>
    public FlowStageEnds(FlowGraph graph, IFlowStageObserver? observer, FlowRun run, Stopwatch stopwatch, CancellationToken caller)
    {
        _observer = observer;
        _run = run;
        _stopwatch = stopwatch;
        _caller = caller;
        _left = graph.Components
            .GroupBy(component => graph.RankOf(component.Name))
            .ToDictionary(stage => stage.Key, stage => new StrongBox<int>(stage.Count()));
    }

    /// <summary>Notes that a component has finished, however it ended, and tells the observer that its stage has ended when it was the stage's last.</summary>
    /// <param name="component">What the component did.</param>
    /// <returns>A task that completes when the end is told; at once when the stage has components still running, or nothing observes the stages.</returns>
    [RunsToCompletion("The stage has ended; a stop would leave it open.")]
    public Task Finished(FlowComponentReport component)
    {
        if (_observer is not { } observer)
        {
            return Task.CompletedTask;
        }

        _finished.Enqueue(component);
        if (Interlocked.Decrement(ref _left[component.Stage].Value) > 0)
        {
            return Task.CompletedTask;
        }

        IReadOnlyList<FlowComponentReport> components = [.. _finished];

        // Why None: the stage's end is recorded however the run ends, and a token would only end a wait for room in the queue of a buffered reporter, which
        // the background writer makes; a cancelled wait would leave the stage open until the end of the flow.
        return observer.StageEnded(
            new FlowStageEnd(
                component.Stage,
                components.Where(finished => finished.Stage == component.Stage).Max(finished => finished.EndedAt),
                _run.ReportOf(_stopwatch.Elapsed, components, _caller.IsCancellationRequested),
                _run.Failure),
            CancellationToken.None);
    }
}
