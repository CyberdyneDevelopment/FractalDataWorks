using Fdw.Abstractions;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Flow;

/// <summary>
/// Runs a flow graph: validates it, starts every component as its own task on bounded channels of row batches, and ends the run
/// when every component has finished (FDW-1386).
/// </summary>
/// <remarks>
/// <para>
/// Back-pressure: a link buffers <see cref="FlowRunOptions.LinkCapacity"/> batches; a writer waits when the link is full.
/// </para>
/// <para>
/// Failure: the first component that fails or throws ends the run. The others are cancelled, their outputs are closed so nothing
/// downstream waits for rows that will not come, and the failure that is returned is the first one, not a cancellation it caused.
/// </para>
/// </remarks>
public sealed class FlowExecutor : IFlowExecutor
{
    private readonly ILogger<FlowExecutor> _logger;

    /// <summary>Initializes a new instance of the <see cref="FlowExecutor"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public FlowExecutor(ILogger<FlowExecutor>? logger = null)
    {
        _logger = logger ?? NullLogger<FlowExecutor>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<FlowRunReport>> Run(FlowGraph graph, FlowRunOptions options, CancellationToken cancellationToken = default)
    {
        var outcome = await Execute(graph, options, cancellationToken).ConfigureAwait(false);
        return !outcome.Result.IsSuccess || outcome.Report is not { } report
            ? outcome.Result.PassUp<FlowRunReport>()
            : Result<FlowRunReport>.Succeeded(report);
    }

    /// <inheritdoc />
    public async Task<FlowRunOutcome> Execute(FlowGraph graph, FlowRunOptions options, CancellationToken cancellationToken = default)
    {
        if (options.LinkCapacity < 1)
        {
            return new FlowRunOutcome(Failure.From(FlowLog<FlowExecutor>.CapacityInvalid(_logger, options.LinkCapacity)), null);
        }

        var valid = FlowGraphValidator.Validate(graph, _logger);
        if (!valid.IsSuccess)
        {
            return new FlowRunOutcome(valid, null);
        }

        var stopwatch = Stopwatch.StartNew();
        var run = FlowRun.Build(graph, options.LinkCapacity, options.PauseGate);
        foreach (var component in graph.Components)
        {
            if (component is IFlowRejectionsBound bound)
            {
                var name = component.Name;
                bound.BindRejections(() => run.RejectedUpstreamOf(graph, name));
            }
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        // Why the graph is opened here: the live view lists a graph's components from the moment it is wired, so a component that waits for its stage is seen waiting.
        using var live = OpenLive(options.Live, graph, run);

        // Why a completion source per component: a component in a later stage waits on the completion of each earlier one, which is
        // set when the component has run and closed its outputs, however it ended.
        var finished = graph.Components.ToDictionary(
            component => component.Name, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), StringComparer.OrdinalIgnoreCase);

        // Why a gate per stage: the first component of a stage to be released tells the observer the stage is starting (FDW-2060), once, and every
        // component of the stage waits for that, so a stage's record exists before anything in it runs.
        var gates = graph.Components.Select(component => graph.RankOf(component.Name)).Distinct()
            .ToDictionary(rank => rank, rank => new StageGate(() => options.Stages is { } observer ? observer.StageStarting(rank, stop.Token) : Task.CompletedTask));

        // Why the end of each stage is told by its last component (FDW-9639): the stage's record is completed when the stage ends, with its own end, and not
        // when the whole flow has ended.
        var ends = new FlowStageEnds(graph, options.Stages, run, stopwatch, cancellationToken);
        var components = await Task.WhenAll(
            graph.Components.Select(component => RunComponent(
                run,
                component,
                options,
                stop,
                WaitFor(graph, component, finished, cancellationToken),
                finished[component.Name],
                graph.RankOf(component.Name),
                new ComponentStages(gates[graph.RankOf(component.Name)], ends),
                live)))
            .ConfigureAwait(false);

        return Outcome(run, stopwatch.Elapsed, components, cancellationToken);
    }

    // Opens the graph in the live view, with what each component holds when the view reads that (FDW-5231); null when no view follows the run.
    private static IFlowLiveGraph? OpenLive(IFlowLiveRun? live, FlowGraph graph, FlowRun run)
    {
        if (live is null)
        {
            return null;
        }

        IReadOnlyList<FlowLiveComponent> components =
            [.. graph.Components.Select(component => new FlowLiveComponent(component.Name, graph.RankOf(component.Name), component.Outputs.Count > 0))];
        return live is IFlowLiveHeldRun held
            ? held.Open(components, () => [.. run.Links.Select(link => link.Count)], run.HeldOf)
            : live.Open(components, () => [.. run.Links.Select(link => link.Count)]);
    }

    // Why the report is built before the outcome is decided: a failed or cancelled run still moved rows and measured its components, and
    // the record of the run needs that to say which component failed and how far the rows got (FDW-1691).
    private FlowRunOutcome Outcome(FlowRun run, TimeSpan elapsed, FlowComponentReport[] components, CancellationToken caller)
    {
        // Why the caller's cancel is decided first (FDW-3784): a component that fails because the run was cancelled did not fail the run, and a
        // report naming it as the failed component would record a cancelled run as a failed one. The report keeps what each component did.
        var report = run.ReportOf(elapsed, components, caller.IsCancellationRequested);
        if (caller.IsCancellationRequested)
        {
            return new FlowRunOutcome(Cancelled.From(FlowLog<FlowExecutor>.RunCancelled(_logger)), report);
        }

        // Why a run a component cancelled ends cancelled (FDW-6067): the component's cancel stopped it and no component failed, so the outcome is that cancel,
        // with the run's own line last, and the report names no failed component, as for the caller's cancel above.
        var stopped = run.Failure;
        if (stopped.IsCancelled)
        {
            return new FlowRunOutcome(stopped.Caused(FlowLog<FlowExecutor>.RunCancelled(_logger)), report);
        }

        if (!stopped.IsSuccess)
        {
            return new FlowRunOutcome(stopped, report);
        }

        FlowLog<FlowExecutor>.RunFinished(_logger, report.Links.Count, report.Links.Sum(l => l.Rows), (long)elapsed.TotalMilliseconds);
        return new FlowRunOutcome(Result.Succeeded(), report);
    }

    // One component, one task. Whatever happens it closes its outputs and releases what it left unread, so no neighbour waits on it.
    [RunsToCompletion("Closes the component's outputs and records its end however the run ended")]
    private async Task<FlowComponentReport> RunComponent(
        FlowRun run, IFlowComponent component, FlowRunOptions options, CancellationTokenSource stop, Task before, TaskCompletionSource done, int stage, ComponentStages stages,
        IFlowLiveGraph? live)
    {
        var ports = run.PortsOf(component.Name);
        var started = DateTimeOffset.UtcNow;
        var succeeded = false;
        var failure = Result.Succeeded();
        try
        {
            // Why the token is read after each wait (FDW-10590): a wait on a task that is already complete ends without a look at the token, so a component that
            // gets here after the run was stopped would open its stage and run.
            await before.WaitAsync(stop.Token).ConfigureAwait(false);
            stop.Token.ThrowIfCancellationRequested();
            await stages.Started.Enter(stop.Token).ConfigureAwait(false);
            stop.Token.ThrowIfCancellationRequested();

            started = DateTimeOffset.UtcNow;
            live?.ComponentStarted(component.Name);
            // Why None on the Task.Run: the component is given stop.Token, which is how it learns of a cancel, and a run that is already stopped
            // ended above, so a second token on the Task.Run would only cancel the start of a delegate that is about to be started.
            var result = await Task.Run(() => component.Run(ports, stop.Token), CancellationToken.None).ConfigureAwait(false);
            succeeded = result.IsSuccess;

            // Why a component's cancel stops the run too (FDW-6067): a cancel answers IsFailure false, and a run that went on after one would end as if every
            // component succeeded. The cancel is recorded whole, so Outcome ends the run cancelled; FlowFailures.Caused would turn it into a failure.
            if (!result.IsSuccess)
            {
                // Why only before the run is stopped: a component that fails once another has stopped the run failed because of the stop, not because of what it called.
                failure = stop.IsCancellationRequested ? Result.Succeeded() : result;
                if (result.IsFailure)
                {
                    FlowLog<FlowExecutor>.ComponentFailedWith(_logger, component.Name, FlowFailures.CodeOf(result));
                }

                Stop(run, stop, component.Name, result.IsFailure
                    ? FlowFailures.Caused(FlowLog<FlowExecutor>.ComponentFailed(_logger, component.Name, FlowFailures.ReasonOf(result)), result)
                    : result);
            }
        }
        catch (OperationCanceledException ex) when (stop.IsCancellationRequested)
        {
            // Another component failed or the caller cancelled; this component's own outcome is not a failure.
            FlowLog<FlowExecutor>.ComponentCancelled(_logger, ex, component.Name);
        }
        catch (Exception ex)
        {
            var threw = Threw(component.Name, ex);
            failure = stop.IsCancellationRequested ? Result.Succeeded() : threw;
            Stop(run, stop, component.Name, threw);
        }
        finally
        {
            ports.FinishOutputs();
            await Release(ports, component.Name, stop.Token).ConfigureAwait(false);
        }

        // Why the end is taken before the completion is set: a source that waits for this one starts after it, so its start is
        // never before this end.
        var report = new FlowComponentReport(component.Name, started, DateTimeOffset.UtcNow, succeeded, stage);
        live?.ComponentEnded(component.Name, succeeded);

        // Why told before the completion is set: a component of a later stage starts when this one's completion is set, and an action among them may report
        // the rows this component carried (FDW-2041); and the stage's record is completed before the next stage's is opened (FDW-9639).
        Tell(options.Progress, component, [.. run.Links.Select(link => link.Count)], report.EndedAt - started, failure);
        try
        {
            await stages.Ends.Finished(report).ConfigureAwait(false);
        }
        finally
        {
            done.TrySetResult();
        }

        return report;
    }

    // Tells whatever counts the rows of the run that a component has finished, with as much as it takes: its outcome, its run time, or the counts alone.
    private static void Tell(IFlowRunProgress? progress, IFlowComponent component, IReadOnlyList<FlowLinkCount> counts, TimeSpan took, Result failure)
    {
        if (progress is IFlowRunOutcomeProgress told)
        {
            told.ComponentFinished(component, counts, took, failure);
        }
        else if (progress is IFlowRunTimedProgress timed)
        {
            timed.ComponentFinished(component, counts, took);
        }
        else
        {
            progress?.ComponentFinished(component, counts);
        }
    }

    // Why Task.CompletedTask when nothing is stated: a component with no stage and no completion line waits for nothing. A component in a stage waits for every
    // component of a lower stage and every component with none to finish (FDW-2040), and any component waits for the components its completion lines name (FDW-3640).
    private static Task WaitFor(FlowGraph graph, IFlowComponent component, Dictionary<string, TaskCompletionSource> finished, CancellationToken cancellationToken)
    {
        var waits = new List<Task>();
        var rank = graph.RankOf(component.Name);
        if (rank > 0)
        {
            foreach (var other in graph.Components)
            {
                if (graph.RankOf(other.Name) < rank)
                {
                    waits.Add(finished[other.Name].Task);
                }
            }
        }

        foreach (var line in graph.Completions)
        {
            if (string.Equals(line.ToComponent, component.Name, StringComparison.OrdinalIgnoreCase))
            {
                waits.Add(finished[line.FromComponent].Task);
            }
        }

        return waits.Count == 0 ? Task.CompletedTask : Task.WhenAll(waits).WaitAsync(cancellationToken);
    }

    private async Task Release(FlowPorts ports, string component, CancellationToken stop)
    {
        try
        {
            var discarded = await ports.DrainInputs(stop).ConfigureAwait(false);
            foreach (var input in discarded)
            {
                FlowLog<FlowExecutor>.InputNotConsumed(_logger, component, input.Key, input.Value);
            }
        }
        catch (OperationCanceledException ex)
        {
            // The run is being stopped; the channels are abandoned with it.
            FlowLog<FlowExecutor>.ReleaseCancelled(_logger, ex, component);
        }
    }

    // A component that throws ends the run with the type of the exception and not its message, which can quote what the run was given. A mapping refusal is the flow's own sentence, so the run
    // keeps it, with the failed result of the mapping first when it carries one (FDW-4197).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result Threw(string component, Exception ex)
    {
        var type = ex.GetType().Name;
        var threw = FlowLog<FlowExecutor>.ComponentThrew(_logger, component, type);
        FlowLog<FlowExecutor>.ComponentThrewAt(_logger, component, type, ex.StackTrace ?? string.Empty);
        var said = FlowLog<FlowExecutor>.ComponentThrewSaying(_logger, component, type, ex.Message);
        if (ex is not FlowMappingRefusedException refused)
        {
            return Failure.From(threw);
        }

        return refused.Failure.IsSuccess ? Failure.From(said) : FlowFailures.Caused(said, refused.Failure);
    }

    private static void Stop(FlowRun run, CancellationTokenSource stop, string component, Result failure)
    {
        run.Fail(component, failure);
        stop.Cancel();
    }

    // What a component tells of its stage: the gate that tells the stage is starting, and what tells it has ended.
    private sealed record ComponentStages(StageGate Started, FlowStageEnds Ends);

    // Tells the observer a stage is starting, once, however many of its components ask: the first to ask starts the telling and every one waits on it.
    private sealed class StageGate
    {
        private readonly Lock _lock = new();
        private readonly Func<Task> _start;
        private Task? _started;

        public StageGate(Func<Task> start)
        {
            _start = start;
        }

        public Task Enter(CancellationToken cancellationToken = default)
        {
            lock (_lock)
            {
                return (_started ??= _start()).WaitAsync(cancellationToken);
            }
        }
    }
}
