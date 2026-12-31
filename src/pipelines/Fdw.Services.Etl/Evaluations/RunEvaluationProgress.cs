using Fdw.Abstractions;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// Reports what each component of a run took in, passed on, rejected, how long it ran and the code it failed with, as a <see cref="ComponentRun"/> judged through
/// <see cref="IEvaluations{TSubject}"/> of components (FDW-3865, FDW-9496), as the components finish. The row figures are read from the link counts; the report is queued and made by one consumer, so a component finishing never
/// waits on an evaluation's consequence. One progress serves one run.
/// </summary>
/// <remarks>
/// Why the end of the run waits a stated time, and not on the run's own token (FDW-7424): the figures a component reported before a cancel are still worth
/// judging, so a cancel does not shorten the wait. What bounds it is a limit the pipeline type declares (<c>EvaluationDrainSeconds</c>), counted from the end
/// of the run: when it passes, the evaluation in flight is cancelled through the token it was given, the figures not yet judged are dropped, and one coded
/// message says how many. An evaluator that ignores its token still cannot hold the run, because <see cref="Drain"/> stops waiting for it.
/// </remarks>
public sealed class RunEvaluationProgress : IFlowRunOutcomeProgress, IDisposable
{
    private readonly string _pipelineName;
    private readonly Guid _tenantId;
    private readonly Guid? _runId;
    private readonly IReadOnlyDictionary<string, Guid> _componentIds;
    private readonly IFlowRunProgress? _inner;
    private readonly ILogger<Graphs.GraphPipeline> _logger;
    private readonly Channel<(long Number, ComponentRun Subject)> _reports =
        Channel.CreateUnbounded<(long, ComponentRun)>(new UnboundedChannelOptions { SingleReader = true });

    // The figures queued and not yet judged, each by its number: whoever takes one out (the consumer when it has judged it, Drain when its limit passed) says
    // what became of it, so no figure is both judged and dropped.
    private readonly ConcurrentDictionary<long, string> _waiting = new();
    private readonly RunEvaluationFindings? _findings;
    private readonly SemaphoreSlim _consumed = new(0, 1);
    private readonly CancellationTokenSource _limit = new();
    private readonly TimeSpan _drainLimit;
    private readonly TimeProvider _clock;

    // Two owners dispose the semaphore and the limit: Dispose, and the consumer, which can outlive the run when an evaluator ignores its token.
    private int _owners = 2;
    private long _queued;

    /// <summary>Initializes a new instance of the <see cref="RunEvaluationProgress"/> class.</summary>
    /// <param name="pipelineName">The pipeline's name.</param>
    /// <param name="tenantId">The tenant the run belongs to.</param>
    /// <param name="runId">The run's identifier, or <see langword="null"/> when the run has none.</param>
    /// <param name="componentIds">The identifier of each component of the graph by its name, as the run's configuration holds them; an evaluation is attached to a component by it.</param>
    /// <param name="evaluations">The evaluations of components, which judge each component's run.</param>
    /// <param name="inner">The progress that is told too, or <see langword="null"/>.</param>
    /// <param name="drainLimit">How long <see cref="Drain"/> waits for the figures to be judged, counted from the call; more than zero.</param>
    /// <param name="clock">The clock the moment each figure is judged at is read from (FDW-9493).</param>
    /// <param name="logger">The logger.</param>
    /// <param name="findings">Collects what the judging came to, for an <c>Evaluate</c>; none for a run that only executes.</param>
    public RunEvaluationProgress(
        string pipelineName, Guid tenantId, Guid? runId, IReadOnlyDictionary<string, Guid> componentIds, IEvaluations<ComponentRun> evaluations, IFlowRunProgress? inner, TimeSpan drainLimit, TimeProvider clock, ILogger<Graphs.GraphPipeline>? logger = null,
        RunEvaluationFindings? findings = null)
    {
        _findings = findings;
        ArgumentException.ThrowIfNullOrWhiteSpace(pipelineName);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(drainLimit, TimeSpan.Zero);
        _drainLimit = drainLimit;
        _pipelineName = pipelineName;
        _componentIds = componentIds;
        _tenantId = tenantId;
        _runId = runId;
        _inner = inner;
        _clock = clock;
        _logger = logger ?? NullLogger<Graphs.GraphPipeline>.Instance;
        _ = Consume(evaluations, _limit.Token);
    }

    /// <inheritdoc/>
    public void ComponentFinished(IFlowComponent component, IReadOnlyList<FlowLinkCount> links) => Finished(component, links, null, Result.Succeeded());

    /// <inheritdoc/>
    public void ComponentFinished(IFlowComponent component, IReadOnlyList<FlowLinkCount> links, TimeSpan runTime) => Finished(component, links, runTime, Result.Succeeded());

    /// <inheritdoc/>
    public void ComponentFinished(IFlowComponent component, IReadOnlyList<FlowLinkCount> links, TimeSpan runTime, Result failure) =>
        Finished(component, links, runTime, failure);

    /// <summary>Waits for every queued report to be made, for at most the drain limit; the executor calls it when the run has ended.</summary>
    /// <returns>A task that completes when the queue is empty, or when the limit has passed and the figures not yet judged are dropped.</returns>
    [RunsToCompletion("Judges what the run reported before it ends; the drain limit bounds the wait")]
    public async Task Drain()
    {
        _reports.Writer.TryComplete();
        _limit.CancelAfter(_drainLimit);
        try
        {
            await _consumed.WaitAsync(_limit.Token).ConfigureAwait(false);

            // Why released again: a second Drain finds the consumer already finished and must not wait for it.
            _ = _consumed.Release();
        }
        catch (OperationCanceledException) when (_limit.IsCancellationRequested)
        {
            // Why the wait ends here: the limit passed.
        }

        // Why after the wait however it ended: a consumer the limit ended can finish before this wait sees the limit, and what it had not judged is still waiting.
        DropWaiting();
    }

    // Takes out what was not judged, says it once and records it for an Evaluate; a consumer that judged everything left nothing.
    private void DropWaiting()
    {
        var dropped = new List<string>();
        foreach (var number in _waiting.Keys)
        {
            if (_waiting.TryRemove(number, out var name))
            {
                dropped.Add(name);
            }
        }

        if (dropped.Count == 0)
        {
            return;
        }

        var said = RunEvaluationLog<Graphs.GraphPipeline>.FiguresDropped(_logger, _pipelineName, dropped.Count, _drainLimit.TotalSeconds);
        foreach (var name in dropped)
        {
            _findings?.NotJudged(name, said.Message);
        }
    }

    /// <summary>Reads what a component took in, passed on and rejected from the link counts of the flow, with its run time and failure code, as the component's run.</summary>
    /// <param name="component">The component.</param>
    /// <param name="links">The count of every link in the flow.</param>
    /// <param name="runTime">How long it ran, or <see langword="null"/> when the executor did not say.</param>
    /// <param name="failure">The failed result the component ended with, or <see langword="null"/> when it did not fail.</param>
    /// <param name="subject">Which component of which run it is: its Id, its "pipeline/component" name, the run's tenant and the run, and when it was measured.</param>
    /// <returns>The component's run; its run time is absent when it is not known, and its result code when it did not fail or its failure carries no code.</returns>
    public static ComponentRun RunOf(
        IFlowComponent component, IReadOnlyList<FlowLinkCount> links, TimeSpan? runTime, Result? failure, ComponentRunSubject subject)
    {
        var errors = component is IFlowErrorOutputs outputs ? outputs.ErrorOutputs : [];
        var from = links.Where(link => Same(link.Link.FromComponent, component.Name)).ToList();
        var rejected = from.Where(link => errors.Contains(link.Link.FromOutput, StringComparer.OrdinalIgnoreCase)).Sum(link => link.Rows);
        return new ComponentRun(
            subject.ComponentId, subject.Name, subject.TenantId, subject.RunId, subject.At,
            links.Where(link => Same(link.Link.ToComponent, component.Name)).Sum(link => link.Rows),
            from.Sum(link => link.Rows) - rejected,
            rejected,
            runTime,
            ResultCodeOf(failure));
    }

    // The code of what the component called: the first coded failure message of its result, which is the one an HTTP answer reports. None for a result that did
    // not fail or carries no coded failure.
    internal static string? ResultCodeOf(Result? failure) => failure?.FirstFailureMessage()?.Code;

    private void Finished(IFlowComponent component, IReadOnlyList<FlowLinkCount> links, TimeSpan? runTime, Result failure)
    {
        if (_inner is IFlowRunOutcomeProgress told && runTime is { } ran)
        {
            told.ComponentFinished(component, links, ran, failure);
        }
        else if (_inner is IFlowRunTimedProgress timed && runTime is { } time)
        {
            timed.ComponentFinished(component, links, time);
        }
        else
        {
            _inner?.ComponentFinished(component, links);
        }

        // Why a component with no identifier is not reported: an evaluation is attached to a component through its identifier, so figures without one belong to
        // no evaluation. It is logged as an error and not guessed from the name (FDW-3865).
        if (!_componentIds.TryGetValue(component.Name, out var componentId) || componentId == Guid.Empty)
        {
            var unattached = RunEvaluationLog<Graphs.GraphPipeline>.ComponentHasNoId(_logger, _pipelineName, component.Name);
            _findings?.NotJudged(string.Concat(_pipelineName, "/", component.Name), unattached.Message);
            return;
        }

        var number = Interlocked.Increment(ref _queued);
        var subject = RunOf(component, links, runTime, failure, new ComponentRunSubject(componentId, string.Concat(_pipelineName, "/", component.Name), _tenantId, _runId, _clock.GetUtcNow()));
        _waiting[number] = subject.Name;
        if (!_reports.Writer.TryWrite((number, subject)))
        {
            // Why taken back: the queue was completed by Drain, so this figure was never queued and nothing is waiting to judge it.
            _ = _waiting.TryRemove(number, out _);
        }
    }

    private async Task Consume(IEvaluations<ComponentRun> evaluations, CancellationToken limit)
    {
        try
        {
            IReadOnlyCollection<Guid>? attached = null;
            await foreach (var (number, subject) in _reports.Reader.ReadAllAsync(limit).ConfigureAwait(false))
            {
                attached ??= await AttachedInTheRun(evaluations, subject, limit).ConfigureAwait(false);
                var judged = await Judge(evaluations, subject, attached.Contains(subject.SubjectId), limit).ConfigureAwait(false);
                if (_waiting.TryRemove(number, out _))
                {
                    _findings?.Add(subject.Name, judged);
                }
            }
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        {
            // Why nothing more is done here: the limit passed, and Drain counts and says what was not judged.
        }
        finally
        {
            // Why a semaphore and not the consumer's task: Drain awaits the end of a loop that started in the constructor, and awaiting a stored task is what VSTHRD003 refuses.
            _ = _consumed.Release();
            LetGo();
        }
    }

    // The components of the run that have an evaluation, read once with the first figure. When it cannot be read every component is asked about by itself, which says why it failed.
    private async Task<IReadOnlyCollection<Guid>> AttachedInTheRun(IEvaluations<ComponentRun> evaluations, ComponentRun first, CancellationToken limit)
    {
        IReadOnlyCollection<Guid> all = [.. _componentIds.Values.Where(id => id != Guid.Empty).Distinct()];
        try
        {
            var read = await evaluations.AttachedAmong(first.Kind, all, limit).ConfigureAwait(false);
            if (read.HasSucceeded(out var attached) && attached is not null)
            {
                return attached;
            }

            // Every component is asked about by itself, and each says why it was not judged.
            read.LogAndEnd(reason => RunEvaluationLog<Graphs.GraphPipeline>.ReportFailed(_logger, _pipelineName, reason.Message));
            return all;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !limit.IsCancellationRequested)
        {
            RunEvaluationLog<Graphs.GraphPipeline>.ReportFailed(_logger, _pipelineName, ex.Message);
            return all;
        }
    }

    // Judges one figure. A cancel by the limit is not caught here: it ends the consumer, and the figure stays waiting for Drain to say it was dropped.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<EvaluationReport>> Judge(IEvaluations<ComponentRun> evaluations, ComponentRun subject, bool isAttached, CancellationToken limit)
    {
        try
        {
            var reported = isAttached
                ? await evaluations.Judge(subject, limit).ConfigureAwait(false)
                : await evaluations.Judge(subject, [], limit).ConfigureAwait(false);
            if (reported.IsFailure)
            {
                RunEvaluationLog<Graphs.GraphPipeline>.ReportFailed(_logger, subject.Name, reported.FailureReason().Message);
            }

            return reported;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !limit.IsCancellationRequested)
        {
            return Failure.From(RunEvaluationLog<Graphs.GraphPipeline>.ReportFailed(_logger, subject.Name, ex.Message));
        }
    }

    // The last owner to let go disposes what both use.
    private void LetGo()
    {
        if (Interlocked.Decrement(ref _owners) == 0)
        {
            _consumed.Dispose();
            _limit.Dispose();
        }
    }

    /// <summary>Lets go of the semaphore and the limit <see cref="Drain"/> uses; call it after <see cref="Drain"/> has returned. They are disposed when the consumer has ended too.</summary>
    public void Dispose()
    {
        if (Interlocked.Decrement(ref _owners) == 0)
        {
            _consumed.Dispose();
            _limit.Dispose();
        }
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
