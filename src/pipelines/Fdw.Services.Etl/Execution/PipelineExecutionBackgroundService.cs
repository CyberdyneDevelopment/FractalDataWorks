using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Extensions;
using Fdw.Conventions;
using Fdw.MessageLogging;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Execution;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Etl.Tracking;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Hubs;
using Fdw.Services.Pipelines.Notifications;
using Fdw.ServiceTypes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Background service that dequeues pipeline execution requests and executes them in scoped
/// DI containers, providing correct service lifetimes and graceful shutdown support.
/// </summary>
/// <remarks>
/// Why BackgroundService with Channel: replaces fire-and-forget Task.Run, giving the host
/// control over in-flight work during shutdown. Each execution gets its own IServiceScope
/// so IExecutionTracker and IDataGateway have correct scoped lifetimes — eliminating the
/// singleton IExecutionTracker hack.
/// </remarks>
public sealed class PipelineExecutionBackgroundService : BackgroundService
{

    private readonly PipelineExecutionQueue _queue;
    private readonly PipelineRunScheduler _scheduler;
    private readonly PipelineRunControl _runControl;
    private readonly IPipelineRunRequestStore _requests;
    private readonly StoredRunsAtStart _storedRuns;
    private readonly PipelineRequestProcessor _processor;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly PipelineStopGrace _grace;
    private readonly CancellationTokenSource _stopRuns = new();
    private readonly ILogger<PipelineExecutionBackgroundService> _logger;
    private readonly IExecutionCompletionSignaler? _completionSignaler;
    private Task<Result<IReadOnlyList<PipelineExecutionRequest>>>? _takenUp;

    /// <summary>
    /// Initializes a new instance of <see cref="PipelineExecutionBackgroundService"/>.
    /// </summary>
    public PipelineExecutionBackgroundService(
        PipelineExecutionQueue queue,
        PipelineRunScheduler scheduler,
        PipelineRunControl runControl,
        IPipelineRunRequestStore requests,
        IPipelineRunHolds holds,
        PipelineRequestProcessor processor,
        IServiceScopeFactory scopeFactory,
        PipelineStopGrace grace,
        ISlotRole role,
        ILogger<PipelineExecutionBackgroundService> logger,
        IExecutionCompletionSignaler? completionSignaler = null)
    {
        _queue = queue;
        _scheduler = scheduler;
        _runControl = runControl;
        _requests = requests;
        _processor = processor;
        _scopeFactory = scopeFactory;
        _grace = grace;
        _logger = logger ?? NullLogger<PipelineExecutionBackgroundService>.Instance;
        _storedRuns = new StoredRunsAtStart(requests, holds, scopeFactory, role, _logger.ForOwner<StoredRunsAtStart>());
        _completionSignaler = completionSignaler;
    }

    /// <inheritdoc/>
    public override void Dispose()
    {
        _stopRuns.Dispose();
        base.Dispose();
    }

    /// <summary>
    /// Opens the queue and takes up the runs the host accepted before it last stopped, which needs the operational store, before the host listens (FDW-8827): a host that cannot read them does not start.
    /// </summary>
    /// <param name="cancellationToken">The host's start token.</param>
    /// <returns>A task that ends when the runs are taken up and the executor is started.</returns>
    /// <exception cref="PipelineStartRefusedException">The queue's size or the stored runs could not be read; their messages were logged where they were made.</exception>
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        PipelineRunRecoveryLog<PipelineExecutionBackgroundService>.StartWorkAsked(_logger, nameof(PipelineExecutionBackgroundService));

        // The queue takes its size from a setting, read here and not when the queue is built, because building it cannot await (FDW-9102): a host that cannot read it does not start.
        var opened = await _queue.Open(_scopeFactory, cancellationToken).ConfigureAwait(false);
        if (!opened.IsSuccess)
        {
            throw new PipelineStartRefusedException(nameof(PipelineExecutionBackgroundService), opened);
        }

        var takenUp = await TakeUp(cancellationToken).ConfigureAwait(false);
        if (!takenUp.HasSucceeded(out var stored))
        {
            throw new PipelineStartRefusedException(nameof(PipelineExecutionBackgroundService), takenUp.PassUp());
        }

        // Before the service that starts stored runs starts.
        foreach (var request in stored ?? [])
        {
            _ = _queue.InHand.Begin(request.ExecutionId);
        }

        await base.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        EtlLog<PipelineExecutionBackgroundService>.BackgroundExecutorStarted(_logger);

        // Why each run on its own task: a run that waits for the pipeline it started has to leave the loop free to start that one.
        // Why a run queues with the scheduler here: runs are queued in the order they were enqueued, and the scheduler starts them as the
        // limits and the tables they write allow (FDW-3085). Only the queueing is in the loop; waiting for a turn is in the run's own task.
        // Why the runs accepted before the host last stopped come first, and not through the queue: they are older than anything the queue holds, and a
        // backlog bigger than the queue's capacity would otherwise wait for a reader that is not started yet (FDW-3216).
        // Why the runs have a token of their own (FDW-3786): the host's stop token ends what the host takes in (the queue, the runs waiting for their turn),
        // but a run in flight is given the stated time to finish before the host stops it, so it follows a second token the host cancels after that time.
        List<Task> running = [];
        var cutOff = Task.FromResult<IReadOnlyList<Task>>([]);
        try
        {
            if (!await StartStoredRuns(running, stoppingToken).ConfigureAwait(false))
            {
                return;
            }

            cutOff = new PipelineCutOffRunRetry(_storedRuns, _queue.InHand, _scopeFactory, (request, token) => StartRun(request, token, _stopRuns.Token), _logger.ForOwner<PipelineCutOffRunRetry>()).Run(stoppingToken);
            await foreach (var request in _queue.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
            {
                running.RemoveAll(task => task.IsCompleted);
                running.Add(await StartRun(request, stoppingToken, _stopRuns.Token).ConfigureAwait(false));
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping: no new run is taken from here on, and the runs in flight are given their time below.
        }

        running.AddRange(await cutOff.ConfigureAwait(false));
        _ = await PipelineRunDrain.Wait(running, _grace.Duration, () => _stopRuns.Cancel(), _logger).ConfigureAwait(false);
        EtlLog<PipelineExecutionBackgroundService>.BackgroundExecutorStopping(_logger);
    }

    // The runs the host accepted before it last stopped are taken up once, by whichever of StartAsync (before the host listens) and the run loop asks first, and the other uses that
    // result (FDW-8827, FDW-9078).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<IReadOnlyList<PipelineExecutionRequest>>> TakeUp(CancellationToken cancellationToken) => _takenUp ??= _storedRuns.TakeUp(cancellationToken);

    // Starts the runs the start work took up, oldest first. False when the start work failed: the host should not have started, and this executor takes nothing from the queue
    // either, so it never runs as if it had read what it could not read.
    private async Task<bool> StartStoredRuns(List<Task> running, CancellationToken stoppingToken)
    {
        var takenUp = await TakeUp(stoppingToken).ConfigureAwait(false);
        if (!takenUp.HasSucceeded(out var takenUpValue) || takenUpValue is null)
        {
            // The executor has no caller; the store has logged why the runs could not be read.
            takenUp.PassUp().LogAndEnd(_ => PipelineRunRecoveryLog<PipelineExecutionBackgroundService>.ExecutorDoesNotRun(_logger));
            return false;
        }

        foreach (var request in takenUpValue)
        {
            running.Add(await StartRun(request, stoppingToken, _stopRuns.Token).ConfigureAwait(false));
        }

        return true;
    }

    // Queues the run with the scheduler, in the order it came, and leaves it waiting for its turn on a task of its own.
    private async Task<Task> StartRun(PipelineExecutionRequest request, CancellationToken stoppingToken, CancellationToken runsToken)
    {
        var admission = await Admit(request, stoppingToken, runsToken).ConfigureAwait(false);

        // Why None on the Task.Run: Admit has registered the run with run control, and RunWhenItsTurn is what disposes that registration; a token on the Task.Run
        // would skip it when the host is already stopping and leave the run registered. RunWhenItsTurn follows both tokens itself.
        return Task.Run(() => RunWhenItsTurn(request, admission, stoppingToken, runsToken), CancellationToken.None);
    }

    // Reads the limits and works out what the run writes, then queues it with the scheduler. A limit that is not set refuses the run: it
    // is completed as failed naming the setting, and never queued. So is a pipeline that does not state a usable number of parallel runs
    // or overflow behavior, and a run past its pipeline's limit when the pipeline refuses (FDW-3117).
    private async Task<RunAdmission> Admit(PipelineExecutionRequest request, CancellationToken stoppingToken, CancellationToken runsToken)
    {
        // Held from here, while the run waits for its turn, so a cancel reaches a queued run as well as a running one (FDW-2950).
        var run = _runControl.Register(request.ExecutionId, runsToken);
        try
        {
            return await AdmitRegistered(request, run, stoppingToken).ConfigureAwait(false);
        }
        catch
        {
            run.Dispose();
            throw;
        }
    }

    private async Task<RunAdmission> AdmitRegistered(PipelineExecutionRequest request, PipelineRunHandle run, CancellationToken stoppingToken)
    {
        var scope = _scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            _processor.EstablishSystemAuthenticationContext(scope.ServiceProvider, request);

            var limits = await PipelineRunLimits.Read(scope.ServiceProvider.GetRequiredService<IEffectiveSettingsProvider>(), request.TenantId, _logger, stoppingToken).ConfigureAwait(false);
            if (!limits.HasSucceeded(out var limitsValue) || limitsValue is null)
            {
                return new RunAdmission(null, new PipelineRunRefusal(PipelineRunOutcomes.RunLimitRefused, limits.PassUp()), run);
            }

            var readings = await PipelineRunReadings.Read(scope.ServiceProvider, request.PipelineId, limitsValue, stoppingToken).ConfigureAwait(false);
            if (readings.Pipeline.IsCancelled)
            {
                throw new OperationCanceledException(stoppingToken);
            }

            if (!readings.Pipeline.HasSucceeded(out var pipelineValue))
            {
                // The cap and the claim key of a pipeline that could not be read are not known, so its run does not start as one that has none.
                return new RunAdmission(null, new PipelineRunRefusal(PipelineRunOutcomes.RunClaimRefused, readings.Pipeline.PassUp()), run);
            }

            var claim = PipelineRunClaims.For(request, pipelineValue, limitsValue, _logger);
            if (!claim.HasSucceeded(out var claimValue) || claimValue is null)
            {
                return new RunAdmission(null, new PipelineRunRefusal(PipelineRunOutcomes.RunClaimRefused, claim.PassUp()), run);
            }

            var place = _scheduler.Queue(claimValue, request.HeldUntil);
            if (request.HeldUntil is null && place.HeldUntil is { } until)
            {
                await RecordHold(request, until, stoppingToken).ConfigureAwait(false);
            }

            return place.IsRefused ? Refused(request, place, run) : new RunAdmission(place, null, run, readings);
        }
    }

    // A run the scheduler held back keeps the time it is held until on its record, so a restart puts it back for that time (FDW-3216). A hold that cannot
    // be recorded is logged by the store and here; the run is held all the same, and a restart would take it up as a run waiting for its turn.
    private async Task RecordHold(PipelineExecutionRequest request, DateTimeOffset until, CancellationToken stoppingToken)
    {
        var recorded = await _requests.RecordHeld(request, until, stoppingToken).ConfigureAwait(false);
        if (recorded.IsFailure)
        {
            // The run is held all the same.
            recorded.LogAndEnd(reason => PipelineRunRecoveryLog<PipelineExecutionBackgroundService>.HoldNotRecorded(_logger, request.ExecutionId, until, reason.Message));
        }
    }

    private RunAdmission Refused(PipelineExecutionRequest request, PipelineRunPlace place, PipelineRunHandle run)
    {
        PipelineRunSchedulerLog<PipelineExecutionBackgroundService>.RunRefused(_logger, request.PipelineName, place.RefusedLimit);
        return new RunAdmission(
            null,
            new PipelineRunRefusal(PipelineRunOutcomes.RunRefused, $"Pipeline '{request.PipelineName}' already has {place.RefusedLimit} runs active, its limit, and its overflow behavior is Refuse."),
            run);
    }

    private async Task RunWhenItsTurn(PipelineExecutionRequest request, RunAdmission admission, CancellationToken stoppingToken, CancellationToken runsToken)
    {
        using var run = admission.Run;
        if (admission.Place is not { } place)
        {
            await _processor.ProcessRequest(request, admission.Refusal, run, runsToken).ConfigureAwait(false);
            return;
        }

        try
        {
            // Why the host's stop token as well (FDW-3786): a run that has not started does not start while the host drains; it stays as it was, with its request.
            using var waiting = CancellationTokenSource.CreateLinkedTokenSource(run.Token, stoppingToken);
            await _scheduler.Wait(place, waiting.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (OperationCanceledException ex) when (run.IsCancelled)
        {
            // Cancelled while it waited: it never ran, so the row only needs closing and anyone waiting on it needs telling.
            PipelineRunControlLog<PipelineExecutionBackgroundService>.RunCancelledWhileWaiting(_logger, ex, request.ExecutionId, request.PipelineName);
            await CancelWaiting(request, run, stoppingToken).ConfigureAwait(false);
            return;
        }

        _scheduler.Hold(place);
        try
        {
            await _processor.ProcessRequest(request, null, run, runsToken, admission.Readings).ConfigureAwait(false);
        }
        finally
        {
            _scheduler.Release(place);
        }
    }

    private sealed record RunAdmission(PipelineRunPlace? Place, PipelineRunRefusal? Refusal, PipelineRunHandle Run, PipelineRunReadings? Readings = null);

    // A run cancelled before it got its place: closes it the way a cancelled run is closed.
    private async Task CancelWaiting(PipelineExecutionRequest request, PipelineRunHandle run, CancellationToken stoppingToken)
    {
        var scope = _scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            _processor.EstablishSystemAuthenticationContext(scope.ServiceProvider, request);
            var owner = await _processor.ResolveOwningOrg(scope.ServiceProvider, request, stoppingToken).ConfigureAwait(false);

            // Why a throw on the host's stop token (FDW-7829): the owner's read is cancelled only when the host stops, and a run that never started then
            // stays as it is, with its request, for the next start (as a wait cut off by the host's stop does), never closed with no organization.
            if (!owner.HasSucceeded(out var organization))
            {
                throw new OperationCanceledException(owner.CurrentMessage, new UnsuccessfulResultException(owner.WithoutValue()), stoppingToken);
            }

            await PipelineRequestProcessor.HandleCancellation(
                scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<IHostPipelineRuns>(), request, organization, PipelineRequestProcessor.CodeOfStop(run), PipelineRequestProcessor.ReasonOfStop(run, request), _completionSignaler, _logger).ConfigureAwait(false);
            _ = await _requests.Forget(request.ExecutionId, stoppingToken).ConfigureAwait(false);
            _queue.InHand.Release(request.ExecutionId);
        }
    }

}
