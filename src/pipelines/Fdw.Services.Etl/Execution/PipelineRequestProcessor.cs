using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data.Extensions;
using Fdw.Conventions;
using Fdw.MessageLogging;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Execution;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Buffering;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Execution.AtOnceRecovery;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Pipelines.Loads;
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
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Runs one stored pipeline request through the engine: opens its scope, moves its record to Running, executes the pipeline as its tenant run and closes the record
/// on every way a run can end (FDW-6631).
/// </summary>
/// <remarks>
/// The queued executor (<see cref="PipelineExecutionBackgroundService"/>) calls it for a run that has taken its place, and the AtOnce runner calls it for a run that
/// starts at once, so both go through the same code. It holds nothing of the queue: admission, the place and its release stay with the executor.
/// </remarks>
public sealed class PipelineRequestProcessor : IPipelineRequestProcessor
{
    internal const string CancelledReason = "Execution was cancelled";

    private readonly IPipelineRunRequestStore _requests;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHostPipelineRuns _pipelineRuns;
    private readonly ILogger<PipelineRequestProcessor> _logger;
    private readonly IExecutionCompletionSignaler? _completionSignaler;

    /// <summary>
    /// Initializes a new instance of <see cref="PipelineRequestProcessor"/>.
    /// </summary>
    /// <param name="requests">The store of the stored requests, from which a run that has ended is removed.</param>
    /// <param name="scopeFactory">The factory of the scope each run gets.</param>
    /// <param name="pipelineRuns">The host's pipeline runs, which name the operational store the run's claim, watermark and metrics row are in.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="completionSignaler">The signaler of a run that has ended, or null when the host has none.</param>
    public PipelineRequestProcessor(
        IPipelineRunRequestStore requests,
        IServiceScopeFactory scopeFactory,
        IHostPipelineRuns pipelineRuns,
        ILogger<PipelineRequestProcessor> logger,
        IExecutionCompletionSignaler? completionSignaler = null)
    {
        _requests = requests;
        _scopeFactory = scopeFactory;
        _pipelineRuns = pipelineRuns;
        _logger = logger ?? NullLogger<PipelineRequestProcessor>.Instance;
        _completionSignaler = completionSignaler;
    }

    /// <inheritdoc />
    Task IPipelineRequestProcessor.ProcessRequest(PipelineExecutionRequest request, PipelineRunRefusal? refusal, PipelineRunHandle run, CancellationToken stoppingToken)
        => ProcessRequest(request, refusal, run, stoppingToken);

    // The readings are the ones the run was admitted with; a run without fresh ones reads its pipeline here, once for its organization, its claim and its work.
    internal async Task ProcessRequest(
        PipelineExecutionRequest request, PipelineRunRefusal? refusal, PipelineRunHandle run, CancellationToken stoppingToken, PipelineRunReadings? admitted = null)
    {
        EtlLog<PipelineRequestProcessor>.ExecutionDequeued(_logger, request.PipelineName, request.ExecutionId);

        var scope = _scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            EtlLog<PipelineRequestProcessor>.ExecutionScopeCreated(_logger, request.ExecutionId);

            EstablishSystemAuthenticationContext(scope.ServiceProvider, request);

            var executionTracker = scope.ServiceProvider.GetRequiredService<IExecutionTracker>();
            var pipelineProvider = scope.ServiceProvider.GetRequiredService<IEtlPipelineProvider>();
            var dataGateways = scope.ServiceProvider.GetRequiredService<IDataGatewayProvider>();
            var broadcaster = scope.ServiceProvider.GetRequiredService<IPipelineStatusBroadcaster>();

            // Why resolved here, after the run is elevated to the system: the writer's own loop writes the run's records as the run's bookkeeping context (FDW-9639).
            var recording = RecordingOf(scope.ServiceProvider, executionTracker);
            var readings = await ReadingsOf(scope.ServiceProvider, request, admitted, stoppingToken).ConfigureAwait(false);
            var owner = OwningOrgOf(request, readings.Pipeline);
            _ = owner.HasSucceeded(out var orgId);

            var keepsRequest = false;
            var claimLeftToLapse = false;
            var begun = false;
            PipelineRunClaimHold? held = null;
            try
            {
                // Why first in the try (FDW-7829): a cancelled read of the owning organization ends the run through the cancel catches below, as any
                // cancel does, never as a run that goes on with no organization.
                ThrowIfCancelled(owner.WithoutValue(), run, stoppingToken);

                // Why before the run is recorded as running (FDW-6939): a run that waits for its claim is not running, and a person's cancel reaches it here as it does a waiting run. The one
                // place for a queued run and a run carried out at once alike; a host that does not run pipelines claims nothing.
                var claimed = await ClaimRun(scope.ServiceProvider, request, readings, refusal, run, stoppingToken).ConfigureAwait(false);
                held = claimed.Hold;
                refusal = claimed.Refusal;
                PipelineRunClaimHold.Current = held;

                // Before anything is written: a stored run can have several starters, and one of them runs it (FDW-10331).
                begun = await MayStart(scope.ServiceProvider, executionTracker, request, held).ConfigureAwait(false);
                keepsRequest = !begun;
                if (!begun)
                {
                    return;
                }

                await GivenAndRunning(recording.Records, broadcaster, request, orgId, stoppingToken).ConfigureAwait(false);
                if (refusal is not null)
                {
                    await EndRefused(recording, broadcaster, request, orgId, refusal).ConfigureAwait(false);
                    return;
                }

                // The stop is written before the run is ended with it.
                var stops = new PipelineRunStopKeeper(_scopeFactory, run, () => new PipelineRunStop(CodeOfStop(run), ReasonOfStop(run, request)), _logger.ForOwner<PipelineRunStopKeeper>());
                await using (stops.ConfigureAwait(false))
                {
                    // Why here and not at the top (FDW-3805): the limit counts from the moment the run starts running, and a refused run never does.
                    using var timeLimit = PipelineRunTimeLimit.Arm(run, request, _logger);
                    await RunPipeline(scope.ServiceProvider, recording, pipelineProvider, dataGateways, broadcaster, request, readings, orgId, run, held, stoppingToken).ConfigureAwait(false);
                }
            }
            // Why a person's cancel (or a timeout) wins over the host's stop (FDW-3880): it was asked for first, so the run ends Cancelled with the records the flow closed for it, and its
            // request is forgotten; it is not left Interrupted to be started again.
            catch (OperationCanceledException ex) when (run.IsCancelled)
            {
                PipelineRunControlLog<PipelineRequestProcessor>.RunCancelledObserved(_logger, ex, request.ExecutionId, request.PipelineName);

                // Why drained first: the cancel reads the run's records and closes them, so the records the run queued (its move to Running) are written before.
                await Drain(recording).ConfigureAwait(false);
                await HandleCancellation(
                    scope.ServiceProvider, _pipelineRuns, request, orgId, CodeOfStop(run), ReasonOfStop(run, request), _completionSignaler, _logger).ConfigureAwait(false);
            }
            // The run has not begun, so it stays stored for the next start.
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested && request.IsStored && !begun)
            {
                keepsRequest = true;
                PipelineRunRecoveryLog<PipelineRequestProcessor>.RunWaitsForNextStart(_logger, request.ExecutionId, request.PipelineName);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Why not cancelled (FDW-3236): Cancelled means a person cancelled the run. A run the host's own stop cut off, after the time it was given
                // (FDW-3786), is marked Interrupted with the records under it, and keeps its stored request, so the next start finds it and applies the
                // retry or leave rule (FDW-3787). A crash leaves the run Running with the same request, and the next start treats it the same way.
                keepsRequest = true;
                PipelineRunRecoveryLog<PipelineRequestProcessor>.RunStoppedWithHost(_logger, request.ExecutionId, request.PipelineName);
                await Drain(recording).ConfigureAwait(false);
                claimLeftToLapse = !(await InterruptRun(scope.ServiceProvider, broadcaster, request, orgId).ConfigureAwait(false)).Settled;
            }
            catch (Exception ex)
            {
                var unhandled = EtlLog<PipelineRequestProcessor>.ExecutionExceptionInBackground(_logger, ex, request.PipelineName, request.ExecutionId);

                // Why recorded too (FDW-3862): an unhandled exception is a failure of the Internal category (the logged message's own code), which an evaluation counts and does not treat as transient.
                await recording.Records.FailureKind(request.ExecutionId, Failure.From(unhandled), CancellationToken.None).ConfigureAwait(false);
                await CompleteWithMetrics(recording, broadcaster, _completionSignaler, _logger,
                    request.ExecutionId, request.PipelineName, orgId,
                    false, PipelineRunOutcomes.Exception.Name, FailureRecordText.Of(Failure.From(unhandled)), 0, 0, 0, 0).ConfigureAwait(false);
            }
            finally
            {
                // Every way the run ends has drained its records already; a way that did not (a fault of the writer) is drained here, before the claim is released.
                await Drain(recording).ConfigureAwait(false);

                // The claim is released when the run ends, which promotes the runs waiting behind it (FDW-6939).
                // Why not for a run its host stopped that could not be judged (FDW-7403): its claim is what the next start's sweep finds it by, so it is left to lapse, and its half-done rule is applied then.
                if (!claimLeftToLapse)
                {
                    await ReleaseClaim(held).ConfigureAwait(false);
                }

                PipelineRunClaimHold.Current = null;
                await Finish(scope.ServiceProvider, recording, request, keepsRequest).ConfigureAwait(false);
            }
        }
    }

    [RunsToCompletion("The record is of a run that has ended; a stop would leave it open.")]
    private Task EndRefused(RunRecording recording, IPipelineStatusBroadcaster broadcaster, PipelineExecutionRequest request, Guid? orgId, PipelineRunRefusal refusal)
        => CompleteWithMetrics(recording, broadcaster, _completionSignaler, _logger,
            request.ExecutionId, request.PipelineName, orgId, refusal.Reason.Succeeded, refusal.Reason.Name, refusal.Message, 0, 0, 0, 0);

    private static RunRecording RecordingOf(IServiceProvider services, IExecutionTracker tracker)
        => new(tracker, services.GetRequiredService<IPipelineRunRecords>(), services.GetRequiredService<BufferedRunWriters>());

    private static async Task<PipelineRunReadings> ReadingsOf(
        IServiceProvider services, PipelineExecutionRequest request, PipelineRunReadings? admitted, CancellationToken stoppingToken)
        => admitted is { AreFresh: true } ? admitted : await PipelineRunReadings.Read(services, request.PipelineId, null, stoppingToken).ConfigureAwait(false);

    [RunsToCompletion("The record is of a run that has ended; a stop would leave it open.")]
    private async Task Finish(IServiceProvider services, RunRecording recording, PipelineExecutionRequest request, bool keepsRequest)
    {
        try
        {
            // Why at the end of the run and not at its start (FDW-3236): a run that ends keeps nothing, but a run that is cut off must still have its request.
            // A request that cannot be removed is logged by the store, and is removed when the host next reads the stored requests, since its run has ended.
            if (keepsRequest)
            {
                return;
            }

            _ = await _requests.Forget(request.ExecutionId, CancellationToken.None).ConfigureAwait(false);

            // Why after the run has ended (FDW-3864): the rule counts the runs including this one. A test run writes no history of its own to count, so it is not judged.
            // Why queued only now (FDW-9639): the report reads the run's record and figures, so it follows the run's Complete and the drain that wrote it. Its own
            // writer is drained before the run's scope ends.
            if (request.TestRowsPerSource is null)
            {
                await services.GetRequiredService<IPipelineFailureReports>()
                    .Report(request.PipelineId, request.PipelineName, request.ExecutionId, request.TenantId, request.ScheduleName, CancellationToken.None).ConfigureAwait(false);
                await Drain(recording).ConfigureAwait(false);
            }
        }
        finally
        {
            // Last: from here on another starter may start the run.
            if (request.IsStored)
            {
                services.GetRequiredService<PipelineRunsInHand>().Release(request.ExecutionId);
            }
        }
    }

    [RunsToCompletion("The run may have been moved; a stop would leave its claim and state wrong.")]
    private async Task<bool> MayStart(IServiceProvider services, IExecutionTracker tracker, PipelineExecutionRequest request, PipelineRunClaimHold? held)
    {
        if (!request.IsStored)
        {
            return true;
        }

        var gate = await PipelineRunStartGate.Ask(services.GetRequiredService<ISlotRole>(), tracker, request, _logger).ConfigureAwait(false);
        if (gate.KeepsClaim && held is not null)
        {
            await held.Abandon().ConfigureAwait(false);
        }

        return gate.Starts;
    }

    // The durable claim of a run before it starts (FDW-6939): the claiming step of the run's own scope, waiting while another run holds a key. A claim that cannot be made refuses the run.
    private async Task<ClaimedRun> ClaimRun(
        IServiceProvider services, PipelineExecutionRequest request, PipelineRunReadings readings, PipelineRunRefusal? refusal, PipelineRunHandle run, CancellationToken stoppingToken)
    {
        // A run already refused is not claimed, and a host that does not run pipelines claims nothing.
        if (refusal is not null || !_pipelineRuns.HostsAtOnceRuns || services.GetService<PipelineRunClaiming>() is not { } claiming)
        {
            return new ClaimedRun(null, refusal);
        }

        // Why both tokens: a person's cancel and the host's stop each end the wait, as they end a run that waits for its place.
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(run.Token, stoppingToken);
        var acquired = await claiming.Acquire(request, readings.Pipeline, readings.Limits, waiting.Token).ConfigureAwait(false);
        return acquired.HasSucceeded(out var acquiredValue) && acquiredValue is { } hold
            ? new ClaimedRun(hold, null)
            : new ClaimedRun(null, new PipelineRunRefusal(PipelineRunOutcomes.RunClaimRefused, acquired.PassUp()));
    }

    [RunsToCompletion("The hold must be given back; a stop would leave it held.")]
    private static async Task ReleaseClaim(PipelineRunClaimHold? held)
    {
        if (held is not null)
        {
            await held.DisposeAsync().ConfigureAwait(false);
        }
    }

    private sealed record ClaimedRun(PipelineRunClaimHold? Hold, PipelineRunRefusal? Refusal);

    // Why SYSTEM here: this is the run's BOOKKEEPING context -- execution records, metrics, status and
    // the configuration reads that build the pipeline. The pipeline's own work never runs under it: it
    // runs as its tenant run, the pipeline's tenant plus the roles the tenant recorded for it (FDW-1087),
    // which RunPipeline establishes around Execute.
    //
    // Why the run's tenant rides on the system context: it never narrows what the run sees; it
    // decides the tenant the rows the run writes default to, through every tenant column's
    // DEFAULT. Without it a tenant's execution records and outputs would land in the default
    // tenant, readable by every tenant. A request with no tenant is work that belongs to none, and
    // its rows land in the default tenant -- the column default, not a choice made here.
    internal void EstablishSystemAuthenticationContext(IServiceProvider services, PipelineExecutionRequest request)
    {
        var accessor = services.GetService<IAuthenticationContextAccessor>();
        if (accessor is null || accessor.Current is not null)
        {
            return;
        }

        accessor.Current = request.TenantId is { } tenantId
            ? new SystemAuthenticationContext(tenantId)
            : new SystemAuthenticationContext();
        EtlLog<PipelineRequestProcessor>.ExecutionElevatedToSystemContext(_logger, request.ExecutionId, request.TenantId);
    }

    // The organization a run's live events are addressed by (FDW-4276). A read that fails is logged and the run's events go to no firehose group, as for a pipeline that
    // states no organization; it is no longer the same answer silently. A cancelled read is passed up as the cancel, and the caller ends the run on it (FDW-7829).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<Guid?>> ResolveOwningOrg(
        IServiceProvider services,
        PipelineExecutionRequest request,
        CancellationToken ct)
    {
        var readings = await PipelineRunReadings.Read(services, request.PipelineId, null, ct).ConfigureAwait(false);
        return OwningOrgOf(request, readings.Pipeline);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<Guid?> OwningOrgOf(PipelineExecutionRequest request, Result<IPipelineImplementationConfiguration> pipeline)
    {
        if (pipeline.IsCancelled)
        {
            return pipeline.PassUp<Guid?>();
        }

        if (!pipeline.HasSucceeded(out var read))
        {
            // The run goes on: the organization only addresses its live events.
            pipeline.LogAndEnd(reason => EtlLog<PipelineRequestProcessor>.OwningOrgNotRead(_logger, request.PipelineId, request.ExecutionId, reason.Message));
            return Result<Guid?>.NoValue();
        }

        return read?.OrganizationId is { } found ? Result<Guid?>.Succeeded(found) : Result<Guid?>.NoValue();
    }

    // What the run was given, then its move to Running, are queued on its records writer (FDW-9639), ahead of its end; anyone watching is told now. A run given no declared
    // parameter, or one whose caller keeps that record, carries none.
    internal static async Task GivenAndRunning(
        IPipelineRunRecords records, IPipelineStatusBroadcaster broadcaster, PipelineExecutionRequest request, Guid? orgId, CancellationToken stoppingToken)
    {
        if (request.GivenParameters is { } given)
        {
            await records.GivenParameters(request.ExecutionId, request.PipelineName, given, stoppingToken).ConfigureAwait(false);
        }

        await records.Running(request.ExecutionId, DateTimeOffset.UtcNow, request.IsStored, stoppingToken).ConfigureAwait(false);
        await broadcaster.BroadcastStatusChange(
            request.PipelineName, request.ExecutionId, "Running", orgId: orgId, cancellationToken: stoppingToken).ConfigureAwait(false);
    }

    // Why None: the run's records are written however the run ended; the drain limit its type declares is what ends the wait, and a drain that gives up says how
    // many it did not write. A drain of a scope already drained returns at once.
    [RunsToCompletion("Writes the run's queued records however the run ended")]
    private static async Task Drain(RunRecording recording) => _ = await recording.Writers.Drain(CancellationToken.None).ConfigureAwait(false);

    // By id: the pipeline the trigger resolved in its caller's view. A name is unique only per tenant.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Task<Result<IEtlPipeline>> PipelineOf(
        IEtlPipelineProvider pipelines, PipelineExecutionRequest request, IPipelineImplementationConfiguration? read, CancellationToken stoppingToken)
        => read is null ? pipelines.Get(request.PipelineId, stoppingToken) : pipelines.Get(read, stoppingToken);

    // Whether the pipeline is on (FDW-11088), then whether it is what the run was started with (FDW-11040); both on the same read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<RunContentRead>> JudgePipeline(
        IServiceProvider services, IAuthenticationContext runAs, PipelineExecutionRequest request, IPipelineImplementationConfiguration? read, CancellationToken stoppingToken)
    {
        var on = await PipelineRunOffCheck.Judge(services, request, read, _logger, stoppingToken).ConfigureAwait(false);
        return !on.HasSucceeded(out var value) || value is null
            ? on
            : await PipelineRunContentCheck.Judge(services, runAs, request, value.Read, _logger, stoppingToken).ConfigureAwait(false);
    }

    // A pipeline that was not read here may name the last run.
    private static bool UsesLastRun(IPipelineImplementationConfiguration? read)
        => read is null || RunFacts.MayName(read, RunFacts.LastSuccessfulRun);

    [ConventionOverride(MaxMethodLines = 110, MaxCyclomaticComplexity = 15)]  // One sequence of steps that each end the run with its reason: identity, pipeline, watermark read, execute, watermark write.
    private async Task RunPipeline(
        IServiceProvider services,
        RunRecording recording,
        IEtlPipelineProvider pipelineProvider,
        IDataGatewayProvider dataGateways,
        IPipelineStatusBroadcaster broadcaster,
        PipelineExecutionRequest request,
        PipelineRunReadings readings,
        Guid? orgId,
        PipelineRunHandle run,
        PipelineRunClaimHold? held,
        CancellationToken stoppingToken)
    {
        var runAs = await ResolveRunIdentity(services, request, _logger, stoppingToken).ConfigureAwait(false);

        // A cancelled identity ends the run as a cancel ends it (FDW-7829), never as RunIdentityRefused; a refusal stays one.
        ThrowIfCancelled(runAs.WithoutValue(), run, stoppingToken);
        if (!runAs.HasSucceeded(out var runAsValue) || runAsValue is null)
        {
            await recording.Records.FailureKind(request.ExecutionId, runAs.PassUp(), stoppingToken).ConfigureAwait(false);
            await CompleteWithMetrics(recording, broadcaster, _completionSignaler, _logger,
                request.ExecutionId, request.PipelineName, orgId,
                false, CodeOfIdentityNotResolved(runAs.PassUp()), FailureRecordText.Of(runAs.PassUp()), 0, 0, 0, 0).ConfigureAwait(false);
            return;
        }

        // From the configuration the run's start read, unless the run waited for its claim since, or that read failed: then it is read here, and the failure is this read's.
        // Why judged before the build and built from the same read (FDW-11040): rights given for one content are never used on another.
        var judged = await JudgePipeline(services, runAsValue, request, readings.FreshPipeline, stoppingToken).ConfigureAwait(false);
        ThrowIfCancelled(judged.WithoutValue(), run, stoppingToken);
        if (!judged.HasSucceeded(out var judgedValue) || judgedValue is null)
        {
            await recording.Records.FailureKind(request.ExecutionId, judged.PassUp(), stoppingToken).ConfigureAwait(false);
            await CompleteWithMetrics(recording, broadcaster, _completionSignaler, _logger,
                request.ExecutionId, request.PipelineName, orgId,
                false, CodeOfPipelineNotRead(judged), FailureRecordText.Of(judged.PassUp()), 0, 0, 0, 0).ConfigureAwait(false);
            return;
        }

        var read = judgedValue.Read;
        var pipelineResult = await PipelineOf(pipelineProvider, request, read, stoppingToken).ConfigureAwait(false);
        if (!pipelineResult.HasSucceeded(out var pipelineResultValue) || pipelineResultValue is null)
        {
            var errorMsg = pipelineResult.NoValueReason().Message;
            LogFailed(request, pipelineResult.PassUp(), errorMsg);
            await recording.Records.FailureKind(request.ExecutionId, pipelineResult.PassUp(), stoppingToken).ConfigureAwait(false);

            await CompleteWithMetrics(recording, broadcaster, _completionSignaler, _logger,
                request.ExecutionId, request.PipelineName, orgId,
                false, CodeOfPipelineNotRead(pipelineResult), FailureRecordText.Of(pipelineResult.PassUp()), 0, 0, 0, 0).ConfigureAwait(false);
            return;
        }

        using var pipeline = pipelineResultValue;

        // Why the start instant is taken here: it is RunStarted for the run's steps and, after a successful run, the watermark the next run
        // reads as LastSuccessfulRun, so the next run's window begins where this one's began.
        var startedAt = DateTimeOffset.UtcNow;
        var watermark = await ReadWatermark(dataGateways, request, UsesLastRun(read), stoppingToken).ConfigureAwait(false);
        if (!watermark.HasSucceeded(out var watermarkValue))
        {
            await recording.Records.FailureKind(request.ExecutionId, watermark.PassUp(), stoppingToken).ConfigureAwait(false);
            await CompleteWithMetrics(recording, broadcaster, _completionSignaler, _logger,
                request.ExecutionId, request.PipelineName, orgId,
                false, PipelineRunOutcomes.WatermarkReadFailed.Name, FailureRecordText.Of(watermark.PassUp()), 0, 0, 0, 0).ConfigureAwait(false);
            return;
        }

        var options = OptionsOf(request, startedAt, watermarkValue?.LastSuccessfulRun) with { PauseGate = run.Gate, StepLimit = Fenced(StepLimitOf(request, startedAt), held) };
        var executeResult = await ExecuteAs(services, runAsValue, pipeline, options, run.Token).ConfigureAwait(false);

        // A run a person cancelled ends as cancelled, not as the failure its runner reports for a stopped run (FDW-2950). A run the host's own stop cut off is
        // not a failure either: it is passed up as a stop, so it stays Running for the next start to find (FDW-3236). A result that is neither a success nor a failure
        // with neither of those set is a stray cancel: thrown, the catch-all records it as an Internal failure, as it does a stray OperationCanceledException
        // (FDW-6065). Read by its status, since IsFailure cannot tell a cancel apart until FDW-6067.
        if (!executeResult.IsSuccess && (run.IsCancelled || stoppingToken.IsCancellationRequested || !executeResult.IsFailure))
        {
            throw new OperationCanceledException(
                executeResult.CurrentMessage, new UnsuccessfulResultException(executeResult.WithoutValue()), run.IsCancelled ? run.Token : stoppingToken);
        }

        if (executeResult.HasSucceeded(out var execute))
        {
            await CompleteSucceededRun(dataGateways, recording, broadcaster, request, orgId, execute!, watermarkValue, UsesLastRun(read), startedAt, stoppingToken).ConfigureAwait(false);
        }
        else
        {
            await CompleteFailedRun(recording, broadcaster, request, orgId, executeResult, stoppingToken).ConfigureAwait(false);
        }
    }

    // A run that succeeded moves the watermark to when it started and completes with its figures; a watermark that cannot be written ends the run as that failure,
    // with the figures the run reached.
    private async Task CompleteSucceededRun(
        IDataGatewayProvider dataGateways,
        RunRecording recording,
        IPipelineStatusBroadcaster broadcaster,
        PipelineExecutionRequest request,
        Guid? orgId,
        IEtlPipelineExecutionResult metrics,
        EtlPipelineWatermarkRecord? watermark,
        bool watermarkWasRead,
        DateTimeOffset startedAt,
        CancellationToken stoppingToken)
    {
        var recorded = await RecordWatermark(dataGateways, request, watermark, watermarkWasRead, startedAt, stoppingToken).ConfigureAwait(false);

        // Why thrown (FDW-6067): a cancelled watermark write ends the run through the cancel catches, as a cancelled run does, never as a run that succeeded.
        if (recorded.IsCancelled)
        {
            throw new OperationCanceledException(stoppingToken);
        }

        if (recorded.IsFailure)
        {
            await recording.Records.FailureKind(request.ExecutionId, recorded, stoppingToken).ConfigureAwait(false);
            await CompleteWithMetrics(recording, broadcaster, _completionSignaler, _logger,
                request.ExecutionId, request.PipelineName, orgId,
                false, PipelineRunOutcomes.WatermarkWriteFailed.Name, FailureRecordText.Of(recorded),
                metrics.RecordsExtracted, metrics.RecordsLoaded, metrics.RecordsFailed,
                (long)metrics.TotalDuration.TotalMilliseconds).ConfigureAwait(false);
            return;
        }

        await CompleteWithMetrics(recording, broadcaster, _completionSignaler, _logger,
            request.ExecutionId, request.PipelineName, orgId,
            true, PipelineRunOutcomes.Success.Name, null,
            metrics.RecordsExtracted,
            metrics.RecordsLoaded,
            metrics.RecordsFailed,
            (long)metrics.TotalDuration.TotalMilliseconds).ConfigureAwait(false);
    }

    private void LogFailed(PipelineExecutionRequest request, Result failure, string words)
    {
        EtlLog<PipelineRequestProcessor>.ExecutionFailedInBackground(_logger, request.PipelineName, request.ExecutionId, FlowFailures.CodeOf(failure));
        EtlLog<PipelineRequestProcessor>.ExecutionFailedSaying(_logger, request.PipelineName, request.ExecutionId, words);
    }

    // A run that failed completes with its failure's reason.
    private async Task CompleteFailedRun(
        RunRecording recording,
        IPipelineStatusBroadcaster broadcaster,
        PipelineExecutionRequest request,
        Guid? orgId,
        Result<IEtlPipelineExecutionResult> executeResult,
        CancellationToken stoppingToken)
    {
        var errorMsg = executeResult.IsFailure ? executeResult.FailureReason().Message : executeResult.CurrentMessage ?? string.Empty;
        LogFailed(request, executeResult.WithoutValue(), errorMsg);
        await recording.Records.FailureKind(request.ExecutionId, executeResult.WithoutValue(), stoppingToken).ConfigureAwait(false);

        // Metrics may be partially populated even on failure; treat as 0 when absent.
        await CompleteWithMetrics(recording, broadcaster, _completionSignaler, _logger,
            request.ExecutionId, request.PipelineName, orgId,
            false, PipelineRunOutcomes.ExecutionFailed.Name, FailureRecordText.Of(executeResult.PassUp()), 0, 0, 0, 0).ConfigureAwait(false);
    }

    // The pipeline's work acts as its run identity (its person, or its tenant run); everything around it stays bookkeeping, and the
    // bookkeeping context comes back whatever the work does.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<IEtlPipelineExecutionResult>> ExecuteAs(
        IServiceProvider services,
        IAuthenticationContext runAs,
        IEtlPipeline pipeline,
        PipelineExecutionOptions options,
        CancellationToken stoppingToken)
    {
        var accessor = services.GetRequiredService<IAuthenticationContextAccessor>();
        var bookkeeping = accessor.Current;
        accessor.Current = runAs;
        try
        {
            // The run carries the parameters the trigger or schedule supplied and the tenant it acts for: the watermark is
            // kept per pipeline per tenant (FDW-1109).
            // The run is the execution it was queued under, and a pipeline it starts acts with its roles (FDW-1381).
            return await pipeline.Execute(options, stoppingToken).ConfigureAwait(false);
        }
        finally
        {
            accessor.Current = bookkeeping;
        }
    }

    // The options a queued run executes with. A request that states a row cap per source is a test run: sources stop at the cap and no
    // destination is written (FDW-1676); a request that states none is a real run.
    // The limit the run's flow takes its steps from (FDW-6141): the request's step limit, counted with the time limit it carries (an at-once run states both); a run whose
    // pipeline states no step limit has none.
    // A run that holds a durable claim asks before each step whether it still does (FDW-6939); a run that holds none takes its steps from its own limit alone.
    private IFlowStepLimit? Fenced(IFlowStepLimit? own, PipelineRunClaimHold? held) =>
        held is null ? own : new PipelineRunClaimFence(own, held.Check, _logger.ForOwner<PipelineRunClaimFence>());

    private PipelineRunStepLimit? StepLimitOf(PipelineExecutionRequest request, DateTimeOffset startedAt) =>
        request.Limits is { } carried
            ? new PipelineRunStepLimit(carried, request.PipelineName, _logger)
            : request.MaxSteps is { } steps && request.TimeoutSeconds is { } seconds
                ? new PipelineRunStepLimit(PipelineRunTimeAndStepLimits.Start(startedAt, seconds, steps), request.PipelineName, _logger)
                : null;

    // A result that neither succeeded nor failed is a cancel (FDW-7829): the run ends the way its catches expect one, on the run's own token when a
    // person cancelled it and on the host's stop token otherwise, the form the execute path's cancel takes.
    internal static void ThrowIfCancelled(Result result, PipelineRunHandle run, CancellationToken stoppingToken)
    {
        if (result.IsCancelled)
        {
            throw new OperationCanceledException(run.IsCancelled ? run.Token : stoppingToken);
        }
    }

    /// <summary>The code a run closes with when the read of its pipeline gave no pipeline (FDW-9496).</summary>
    /// <typeparam name="T">The type the read was declared to carry.</typeparam>
    /// <param name="read">The read of the run's pipeline, which gave none.</param>
    /// <returns><c>PipelineNotFound</c> for a read that found no pipeline; the read's own code for a read that failed, or none when it states no code.</returns>
    // Why two codes: a run a store outage stopped is not recorded as a run of a missing pipeline.
    internal static string? CodeOfPipelineNotRead<T>(Result<T> read) => read.IsNone ? PipelineRunOutcomes.PipelineNotFound.Name : read.ReasonCode();

    /// <summary>The code a run closes with when its run identity was not resolved.</summary>
    /// <param name="resolved">The failed resolution of the run's identity.</param>
    /// <returns><c>RunIdentityUnreadable</c> when the failure's category is one a new try can pass; <c>RunIdentityRefused</c> otherwise.</returns>
    // Why two codes: a store or a service that did not answer is not a refusal of the person, and a caller tells the two apart by the code, not by the text. The run never
    // starts with permissions that could not be read either way.
    internal static string CodeOfIdentityNotResolved(Result resolved) =>
        FailureCategory.Of(resolved) is { IsRetryable: true } ? PipelineRunOutcomes.RunIdentityUnreadable.Name : PipelineRunOutcomes.RunIdentityRefused.Name;

    internal static PipelineExecutionOptions OptionsOf(PipelineExecutionRequest request) => OptionsOf(request, null, null);

    // The same, for a run the host started: it states when the run started (RunStarted) and, when the pipeline has a successful run on record,
    // that run's start time as the LastSuccessfulRun parameter (FDW-1982). A LastSuccessfulRun the caller supplied is kept: it overrides the stored one.
    internal static PipelineExecutionOptions OptionsOf(PipelineExecutionRequest request, DateTimeOffset? startedAt, DateTimeOffset? lastSuccessfulRun)
    {
        var parameters = request.Parameters;
        if (lastSuccessfulRun is { } last && (parameters is null || !parameters.Keys.Any(key => string.Equals(key, RunFacts.LastSuccessfulRun, StringComparison.OrdinalIgnoreCase))))
        {
            var merged = parameters is null
                ? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, object?>(parameters, StringComparer.OrdinalIgnoreCase);
            merged[RunFacts.LastSuccessfulRun] = last;
            parameters = merged;
        }

        var options = PipelineExecutionOptions.Production with
        {
            Parameters = parameters,
            RunStarted = startedAt,
            TenantId = request.TenantId,
            ExecutionId = request.ExecutionId,
            RunRoles = request.RunRoles,
            PersonId = request.PersonId,
            ContinuesRun = request.ContinuesRun,
            Content = request.Content
        };
        return request.TestRowsPerSource is { } rows
            ? options with { IsTestMode = true, MaxRowsPerSource = rows, SkipDestinationWrites = true }
            : options;
    }

    // The pipeline's watermark row for the run's tenant, read once as the run starts. ResolveTenantRun has already refused a run with no tenant, so
    // a request without one is refused here too and never reads a row for a made-up tenant.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<EtlPipelineWatermarkRecord?>> ReadWatermark(
        IDataGatewayProvider dataGateways, PipelineExecutionRequest request, bool usesLastRun, CancellationToken stoppingToken)
    {
        if (request.TenantId is not { } tenantId)
        {
            return Failure.From(EtlLog<PipelineRequestProcessor>.ExecutionRefusedNoTenant(_logger, request.ExecutionId, request.PipelineName));
        }

        if (!usesLastRun)
        {
            return Result<EtlPipelineWatermarkRecord?>.NoValue();
        }

        return await PipelineWatermarks.Read(
            dataGateways.ByName(DataGatewayNames.HostServices), _pipelineRuns.OperationalConnection, request.PipelineId, tenantId, request.PipelineName, _logger, stoppingToken)
            .ConfigureAwait(false);
    }

    // A real run that succeeded moves the watermark to when it started. A test run writes nothing, so it never moves it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RecordWatermark(
        IDataGatewayProvider dataGateways, PipelineExecutionRequest request, EtlPipelineWatermarkRecord? existing, bool wasRead,
        DateTimeOffset startedAt, CancellationToken stoppingToken)
    {
        if (request.TestRowsPerSource is not null)
        {
            return Result.Succeeded();
        }

        if (request.TenantId is not { } tenantId)
        {
            return Failure.From(EtlLog<PipelineRequestProcessor>.ExecutionRefusedNoTenant(_logger, request.ExecutionId, request.PipelineName));
        }

        if (!wasRead)
        {
            return await PipelineWatermarks.Advance(
                dataGateways.ByName(DataGatewayNames.HostServices), _pipelineRuns.OperationalConnection, request.PipelineId, tenantId, startedAt, request.ExecutionId,
                request.PipelineName, _logger, stoppingToken).ConfigureAwait(false);
        }

        return await PipelineWatermarks.Record(
            dataGateways.ByName(DataGatewayNames.HostServices), _pipelineRuns.OperationalConnection, existing, request.PipelineId, tenantId, startedAt, request.ExecutionId,
            request.PipelineName, _logger, stoppingToken).ConfigureAwait(false);
    }

    // The identity a run's work acts as. A run a person started acts as that person (FDW-6137): their live membership and permissions in the run's
    // tenant, narrowed to what the run's roles carry, so the connection reads only the person's rows. A run with no person acts as its tenant run.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<IAuthenticationContext>> ResolveRunIdentity(
        IServiceProvider services,
        PipelineExecutionRequest request,
        ILogger<PipelineRequestProcessor> logger,
        CancellationToken stoppingToken)
    {
        // A cancelled run resolves no identity and reads nothing; the token is passed to every read below as well.
        if (stoppingToken.IsCancellationRequested)
        {
            return Cancelled.From(RunPersonLog<PipelineRequestProcessor>.RunIdentityCancelled(logger, request.ExecutionId, request.PipelineName));
        }

        if (request.PersonId is not { } personId)
        {
            var tenantRun = await ResolveTenantRun(services, request, logger, stoppingToken).ConfigureAwait(false);
            return tenantRun.HasSucceeded(out var tenantRunValue) && tenantRunValue is { } run
                ? Result<IAuthenticationContext>.Succeeded(run)
                : tenantRun.PassUp<IAuthenticationContext>();
        }

        // The empty tenant is no tenant (FDW-7989): a run acts in the tenant it runs for, and none is assumed.
        if (request.TenantId is not { } tenantId || tenantId == Guid.Empty)
        {
            return Failure.From(EtlLog<PipelineRequestProcessor>.ExecutionRefusedNoTenant(logger, request.ExecutionId, request.PipelineName));
        }

        return await PipelineRunPerson.Resolve(services, request, personId, tenantId, logger, stoppingToken).ConfigureAwait(false);
    }

    // The identity a run with no person acts as (FDW-1087): the pipeline's tenant and the roles that tenant recorded
    // for the pipeline, resolved now so a role change applies to the next run. A run with no tenant, a
    // pipeline with no roles in it, or a recorded role that no longer exists is refused -- never run as
    // the system, never as someone else. The empty tenant is no tenant: refused here with its code, where the context would throw (FDW-7989).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<TenantRunAuthenticationContext>> ResolveTenantRun(
        IServiceProvider services,
        PipelineExecutionRequest request,
        ILogger<PipelineRequestProcessor> logger,
        CancellationToken stoppingToken)
    {
        if (request.TenantId is not { } tenantId || tenantId == Guid.Empty)
        {
            return Failure.From(EtlLog<PipelineRequestProcessor>.ExecutionRefusedNoTenant(logger, request.ExecutionId, request.PipelineName));
        }

        // The roles are the run's own (FDW-1161): expanded now, so a role changed since the run was accepted applies to this run,
        // and a role that no longer exists refuses it.
        var granted = await services.GetRequiredService<IRoleGrants>()
            .Get(request.RunRoles, stoppingToken).ConfigureAwait(false);
        if (granted.IsCancelled)
        {
            return granted.PassUp<TenantRunAuthenticationContext>();
        }

        if (!granted.HasSucceeded(out var grantedValue) || grantedValue is null)
        {
            // Why the read's own failure is kept under the refusal: its category tells a role that no longer exists from a store that did not answer.
            var notResolved = EtlLog<PipelineRequestProcessor>.ExecutionRefusedRunRoles(logger, request.ExecutionId, request.PipelineName, granted.CurrentMessage);
            return granted.IsFailure
                ? granted.Caused(notResolved).PassUp<TenantRunAuthenticationContext>()
                : Failure.From(notResolved);
        }

        EtlLog<PipelineRequestProcessor>.ExecutionActingAsTenantRun(logger, request.ExecutionId, request.PipelineId, tenantId,
            string.Join(", ", request.RunRoles));
        return Result<TenantRunAuthenticationContext>.Succeeded(new TenantRunAuthenticationContext(
            request.PipelineId, request.PipelineName, tenantId, request.RunRoles, [.. grantedValue]));
    }

    // Ends a run the host stopped, by the run mode its own record states (FDW-7403). A run carried out at once keeps no stored request and is never started again, so it ends half done as its pipeline's
    // rule says, through the one judgment that ends a run whose host died (it writes the run's row and its records); a queued run keeps its stored request, its records are closed here, and the next
    // start decides what becomes of it. Anyone watching is told, unless the run could not be judged: it is then left open, and its claim lapses and brings it to the sweep.
    [RunsToCompletion("The record is of a run that has ended; a stop would leave it open.")]
    internal async Task<IAtOnceRunEnd> InterruptRun(
        IServiceProvider services, IPipelineStatusBroadcaster broadcaster, PipelineExecutionRequest request, Guid? orgId)
    {
        var ended = await EndRunCarriedOutAtOnce(services, request).ConfigureAwait(false);
        if (!ended.Settled)
        {
            return ended;
        }

        const string message = "The host stopped while the run was running";
        if (!ended.EndedHere)
        {
            await CloseQueuedRunWithHost(services, request, message).ConfigureAwait(false);
        }

        await broadcaster.BroadcastStatusChange(request.PipelineName, request.ExecutionId, "Interrupted", message, orgId).ConfigureAwait(false);
        // Whoever waits on a run the host's stop cut off is told of a transient failure, not of a cancel (FDW-6065); what becomes of the run is its mode's (FDW-7403).
        _completionSignaler?.Signal(
            request.ExecutionId, Failure.From(PipelineRunControlLog<PipelineRequestProcessor>.RunInterruptedForWaiter(_logger, request.ExecutionId, request.PipelineName)));
        return ended;
    }

    // A run with no tenant cannot be a run carried out at once (it claims by its tenant), so it is a queued run, and the missing tenant is logged.
    [RunsToCompletion("The record is of a run that has ended; a stop would leave it open.")]
    private async Task<IAtOnceRunEnd> EndRunCarriedOutAtOnce(IServiceProvider services, PipelineExecutionRequest request)
    {
        if (request.TenantId is not { } tenant)
        {
            _ = PipelineRunRecoveryLog<PipelineRequestProcessor>.RunHasNoTenant(_logger, request.ExecutionId, request.PipelineName);
            return AtOnceRunEnds.NotOpenAtOnce;
        }

        return await services.GetRequiredService<PipelineAtOnceRecovery>().EndStoppedRun(tenant, request.ExecutionId, CancellationToken.None).ConfigureAwait(false);
    }

    [RunsToCompletion("The record is of a run that has ended; a stop would leave it open.")]
    private async Task CloseQueuedRunWithHost(IServiceProvider services, PipelineExecutionRequest request, string message)
    {
        PipelineRunRecoveryLog<PipelineRequestProcessor>.RunInterruptedByStop(_logger, request.ExecutionId, request.PipelineName, SettingDefinitions.MaxPipelineRunRestarts);
        var closed = await OpenRunRecords.Of(services, _pipelineRuns.OperationalConnection, _logger)
            .Close(request.ExecutionId, ExecutionStateTypes.Interrupted, "ServerStopped", message, CancellationToken.None).ConfigureAwait(false);
        if (closed.IsFailure)
        {
            // The host is stopping; the next start finds the open record and closes it.
            closed.LogAndEnd(reason => PipelineRunRecoveryLog<PipelineRequestProcessor>.RecordNotClosed(_logger, request.ExecutionId, reason.Message));
        }
    }

    // Why a stopped run is told apart in this order (FDW-3865): a time limit that passed is the run's own, an evaluation that fired is a stated rule, and anything else is
    // a person's cancel. An evaluation stop is recorded only when nothing had ended the run before it (PipelineRunHandle.StopForEvaluation).
    internal static IPipelineRunOutcome CodeOfStop(PipelineRunHandle run) =>
        run.IsTimedOut ? PipelineRunOutcomes.TimedOut : run.IsEvaluationStopped ? PipelineRunOutcomes.EvaluationStopped : PipelineRunOutcomes.Cancelled;

    internal static string ReasonOfStop(PipelineRunHandle run, PipelineExecutionRequest request) =>
        run.IsTimedOut ? PipelineRunTimeLimit.Reason(request)
        : run.EvaluationReason is { } evaluation ? evaluation
        : run.ParentReason is { } parent ? parent
        : CancelledReason;

    // Ends a run that was cancelled (or timed out, FDW-3784): the run and every open record under it are closed with the state the stop names, with the code and a message
    // that says how far it got, the run's row in the metrics table is closed the same way, and anyone watching it is told. A run that passed its time limit ends TimedOut
    // (FDW-4278) and any other stop ends Cancelled; a timed-out run is not restarted, since its request is not kept for a run in a state that has ended. The figures are read before the closing,
    // from the events its stages wrote when they finished; a run whose records cannot be read is closed with the reason alone and the failure is logged.
    [RunsToCompletion("The run was cancelled; the cancel must not stop the writes that record it.")]
    internal static async Task HandleCancellation<TOwner>(
        IServiceProvider services,
        IHostPipelineRuns pipelineRuns,
        PipelineExecutionRequest request,
        Guid? orgId,
        IPipelineRunOutcome stop,
        string reason,
        IExecutionCompletionSignaler? completionSignaler,
        ILogger<TOwner> logger)
    {
        var tracking = await RunTrackingReader.Read(services.GetRequiredService<IExecutionTracker>(), request.ExecutionId, CancellationToken.None).ConfigureAwait(false);
        // A run whose records cannot be read is closed all the same, with the reason alone.
        tracking.LogAndEnd(notRead => PipelineRunRecoveryLog<TOwner>.CancelledRunNotRead(logger, request.ExecutionId, notRead.Message));
        _ = tracking.HasSucceeded(out var read);
        var message = read is { } records ? CancelledRunMessage.Of(reason, records) : reason;
        // The stop states the state its run ends in: TimedOut for a run its time limit stopped, Cancelled for any other stop.
        var endState = stop.ClosesIn;
        var closed = await OpenRunRecords.Of(services, pipelineRuns.OperationalConnection, logger)
            .Close(request.ExecutionId, endState, stop.Name, message, CancellationToken.None).ConfigureAwait(false);
        if (closed.IsFailure)
        {
            // The run has ended: its metrics row is still written, and whoever waits on it is told.
            closed.LogAndEnd(notClosed => EtlLog<TOwner>.CancellationCompleteFailed(logger, request.ExecutionId, notClosed.Message));
        }

        await PipelineRunRecords.WriteMetricsRow(services.GetRequiredService<IDataGatewayProvider>(), pipelineRuns, logger, request.ExecutionId, new ExecutionUpdateRecord
        {
            Status = endState.Name,
            CompletedAt = DateTimeOffset.UtcNow,
            DurationMs = read?.RunTimeMs,
            ErrorMessage = message,
        }).ConfigureAwait(false);

        await services.GetRequiredService<IPipelineStatusBroadcaster>().BroadcastStatusChange(request.PipelineName, request.ExecutionId, endState.Name, message, orgId, CancellationToken.None).ConfigureAwait(false);

        // Whoever waits on the run is given how it ended (FDW-6065): a run that passed its time limit failed; a person's cancel and a threshold stop both end it
        // Cancelled, so it is passed up as cancelled, whole.
        completionSignaler?.Signal(request.ExecutionId, string.Equals(endState.Name, ExecutionStateTypes.TimedOut.Name, StringComparison.Ordinal)
            ? Failure.From(PipelineRunControlLog<TOwner>.RunEndedFailedForWaiter(logger, request.ExecutionId, request.PipelineName, stop.Name, message))
            : Cancelled.From(PipelineRunControlLog<TOwner>.RunEndedCancelledForWaiter(logger, request.ExecutionId, request.PipelineName, endState.Name, stop.Name)));
    }

    // Why a run's own end writes nothing to a record that is already closed (FDW-6986): the recovery of half-done runs may have ended it first, with its own state and reason, and the run's end must
    // neither reopen it nor overwrite it, so the row ends the same whichever of the two comes last. A record that cannot be read is not taken as closed.
    [RunsToCompletion("The record is of a run that has ended; a stop would leave it open.")]
    private static async Task<bool> AlreadyClosed(IExecutionTracker executionTracker, Guid executionId, ILogger<PipelineRequestProcessor> logger)
    {
        var existing = await executionTracker.GetItem(executionId, CancellationToken.None).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue))
        {
            // The run's own end is written all the same.
            existing.LogAndEnd(reason => PipelineRunRecoveryLog<PipelineRequestProcessor>.EndedRunNotRead(logger, executionId, reason.Message));
            return false;
        }

        if (existingValue is not { } item || !item.State.IsTerminal)
        {
            return false;
        }

        _ = PipelineAtOnceRecoveryLog<PipelineRequestProcessor>.RunAlreadyClosed(logger, executionId, item.State.Name);
        return true;
    }

    /// <summary>
    /// Ends a run (FDW-9639): its end (the metrics row, then its execution item completed) is queued on the run's records writer behind its move to Running, the
    /// writer is drained, and only then is anyone watching told and the waiter signaled, so whoever is told the run ended reads its end.
    /// </summary>
    /// <param name="recording">The run's record keeping.</param>
    /// <param name="broadcaster">Tells anyone watching.</param>
    /// <param name="completionSignaler">Signals a caller that awaits the run, or null when the host has none.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="pipelineName">The run's pipeline.</param>
    /// <param name="orgId">The organization the run's live events are addressed by.</param>
    /// <param name="success">Whether the run succeeded.</param>
    /// <param name="resultCode">The code the run ended with.</param>
    /// <param name="resultMessage">The message the run ended with.</param>
    /// <param name="recordsExtracted">The rows the run read.</param>
    /// <param name="recordsLoaded">The rows the run wrote.</param>
    /// <param name="recordsFailed">The rows the run rejected.</param>
    /// <param name="durationMs">How long the run took, in milliseconds.</param>
    /// <returns>A task that completes when the run's end is written, broadcast and signaled.</returns>
    [RunsToCompletion("The record is of a run that has ended; a stop would leave it open.")]
    internal static async Task CompleteWithMetrics(
        RunRecording recording,
        IPipelineStatusBroadcaster broadcaster,
        IExecutionCompletionSignaler? completionSignaler,
        ILogger<PipelineRequestProcessor> logger,
        Guid executionId,
        string pipelineName,
        Guid? orgId,
        bool success,
        string? resultCode,
        string? resultMessage,
        long recordsExtracted,
        long recordsLoaded,
        long recordsFailed,
        long durationMs)
    {
        // Why read before the end is queued: nothing the run queued can close its record, so the read answers the same whether or not the move to Running is written yet.
        if (await AlreadyClosed(recording.Tracker, executionId, logger).ConfigureAwait(false))
        {
            return;
        }

        await recording.Records.Ended(new PipelineRunEnd(
            executionId, success, resultCode, resultMessage, recordsExtracted, recordsLoaded, recordsFailed, durationMs, DateTimeOffset.UtcNow)).ConfigureAwait(false);
        await Drain(recording).ConfigureAwait(false);

        await broadcaster.BroadcastCompletion(new PipelineExecutionComplete
        {
            PipelineName = pipelineName,
            ExecutionId = executionId,
            Success = success,
            Status = success ? "Succeeded" : "Failed",
            RecordsExtracted = (int)recordsExtracted,
            RecordsLoaded = (int)recordsLoaded,
            RecordsFailed = (int)recordsFailed,
            DurationMs = durationMs,
            ErrorMessage = resultMessage
        }, orgId).ConfigureAwait(false);

        completionSignaler?.Signal(executionId, success
            ? Result.Succeeded()
            : Failure.From(PipelineRunControlLog<PipelineRequestProcessor>.RunEndedFailedForWaiter(logger, executionId, pipelineName, resultCode ?? string.Empty, resultMessage ?? string.Empty)));
    }
}
