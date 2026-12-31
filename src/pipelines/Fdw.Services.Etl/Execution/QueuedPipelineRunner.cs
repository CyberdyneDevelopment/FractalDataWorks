using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data.Extensions;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Pipelines.Notifications;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Pipelines;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The runner of the Queued run mode (FDW-6131): records the run, keeps and queues its request, and leaves it to the host's executor
/// (<see cref="PipelineExecutionBackgroundService"/>), which runs it when its turn comes.
/// </summary>
/// <remarks>
/// <para>
/// A run whose execution the runner opens is: an execution item (the child of the run that started it and carrying its correlation, when one did), the run
/// row that holds its start and end, the parameters it was given on its record, and a queued request that carries the tenant, the roles and the typed
/// parameters. A run whose execution its caller opened (<see cref="PipelineStart.Opened"/>) is queued as the caller prepared it: no second record, no
/// value read again, no parameter recorded again.
/// </para>
/// <para>
/// Why the runner refuses instead of choosing: the tenant, the roles, the cause and the pipeline are the caller's to state. A start that leaves one out is
/// not given the surroundings' (no ambient tenant, no empty role list).
/// </para>
/// </remarks>
public sealed class QueuedPipelineRunner : IPipelineRunner
{
    private const string ModeName = "Queued";

    private readonly IPipelineExecutionQueue _queue;
    private readonly PipelineRunScheduler _scheduler;
    private readonly IPipelineStatusBroadcaster _broadcaster;
    private readonly IExecutionCompletionSignaler? _signaler;
    private readonly PipelineRunOpening _opening;
    private readonly ILogger<QueuedPipelineRunner> _logger;

    /// <summary>Initializes a new instance of the <see cref="QueuedPipelineRunner"/> class.</summary>
    /// <param name="tracker">Creates and closes the execution item of the run.</param>
    /// <param name="dataGateways">Writes the run row.</param>
    /// <param name="queue">Takes the request the executor runs.</param>
    /// <param name="scheduler">Decides how many pipelines run at once; a run that waits on a pipeline it started hands its place back.</param>
    /// <param name="broadcaster">Announces that the run was triggered.</param>
    /// <param name="origins">Makes what the run's row states about where it came from: the person, the run mode, the host and the slot (FDW-6519).</param>
    /// <param name="settings">The settings the length of a chain of runs is judged against (FDW-6135).</param>
    /// <param name="pipelineRuns">The host's pipeline runs, which name the operational store the run's row is kept in.</param>
    /// <param name="signaler">Keeps a run's completion for a caller that awaits it (optional; a host that orchestrates has one).</param>
    /// <param name="logger">The logger.</param>
    public QueuedPipelineRunner(
        IExecutionTracker tracker,
        IDataGatewayProvider dataGateways,
        IPipelineExecutionQueue queue,
        PipelineRunScheduler scheduler,
        IPipelineStatusBroadcaster broadcaster,
        IPipelineRunOrigins origins,
        IEffectiveSettingsProvider settings,
        IHostPipelineRuns pipelineRuns,
        IExecutionCompletionSignaler? signaler = null,
        ILogger<QueuedPipelineRunner>? logger = null)
        : this(
            queue, scheduler, broadcaster, signaler, logger,
            new PipelineRunOpening(
                tracker, dataGateways, origins, settings, pipelineRuns, null, signaler, ModeName, logger?.ForOwner<PipelineRunOpening>() ?? NullLogger<PipelineRunOpening>.Instance))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="QueuedPipelineRunner"/> class that stores each run in one transaction (FDW-10386).</summary>
    /// <param name="tracker">The execution tracker.</param>
    /// <param name="dataGateways">The data gateways.</param>
    /// <param name="queue">The execution queue.</param>
    /// <param name="scheduler">The run scheduler.</param>
    /// <param name="broadcaster">The status broadcaster.</param>
    /// <param name="origins">The run origins.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="pipelineRuns">The host's pipeline run settings.</param>
    /// <param name="acceptance">Stores the runs.</param>
    /// <param name="signaler">The completion signaler (optional).</param>
    /// <param name="logger">The logger.</param>
    public QueuedPipelineRunner(
        IExecutionTracker tracker,
        IDataGatewayProvider dataGateways,
        IPipelineExecutionQueue queue,
        PipelineRunScheduler scheduler,
        IPipelineStatusBroadcaster broadcaster,
        IPipelineRunOrigins origins,
        IEffectiveSettingsProvider settings,
        IHostPipelineRuns pipelineRuns,
        IPipelineRunAcceptance acceptance,
        IExecutionCompletionSignaler? signaler = null,
        ILogger<QueuedPipelineRunner>? logger = null)
        : this(
            queue, scheduler, broadcaster, signaler, logger,
            new PipelineRunOpening(
                tracker, dataGateways, origins, settings, pipelineRuns, acceptance, signaler, ModeName, logger?.ForOwner<PipelineRunOpening>() ?? NullLogger<PipelineRunOpening>.Instance))
    {
    }

    private QueuedPipelineRunner(
        IPipelineExecutionQueue queue,
        PipelineRunScheduler scheduler,
        IPipelineStatusBroadcaster broadcaster,
        IExecutionCompletionSignaler? signaler,
        ILogger<QueuedPipelineRunner>? logger,
        PipelineRunOpening opening)
    {
        _queue = queue;
        _scheduler = scheduler;
        _broadcaster = broadcaster;
        _opening = opening;
        _signaler = signaler;
        _logger = logger ?? NullLogger<QueuedPipelineRunner>.Instance;
    }

    /// <inheritdoc />
    public IPipelineRunMode RunMode { get; } = PipelineRunModes.ByName(ModeName);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Guid>> Start(PipelineStart start, IPipelineImplementationConfiguration pipeline, CancellationToken cancellationToken = default)
    {
        if (start.Opened is { } opened)
            return await QueueOpened(start, pipeline, opened, cancellationToken).ConfigureAwait(false);

        var planned = await _opening.Plan(start, pipeline, cancellationToken).ConfigureAwait(false);
        if (!planned.HasSucceeded(out var plannedValue) || plannedValue is not { } plan)
            return planned.PassUp<Guid>();

        var heldUntil = _scheduler.HeldUntilDue(start.DueAt);
        var stored = await _opening.Open(
            start, plan,
            id => PipelineRunOpening.RequestOf(
                start, pipeline, id, plan.Values, start.TimeoutSeconds, maxSteps: null, PipelineRunOpening.GivenParameters(start, plan), heldUntil: heldUntil),
            cancellationToken).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var storedValue) || storedValue is not { } run)
            return stored.PassUp<Guid>();

        using (run)
        {
            return run.Request is { } request
                ? await Queue(start, pipeline, request).ConfigureAwait(false)
                : Result<Guid>.Succeeded(run.ExecutionId);
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Await(Guid executionId, CancellationToken cancellationToken = default)
    {
        if (_signaler is not { } signaler)
            return Failure.From(PipelineRunStartLog<QueuedPipelineRunner>.RunCompletionNotKept(_logger, executionId));

        try
        {
            // The run that waits hands its place back, so the pipeline it started can run; it takes the place again when that ends.
            var handedBack = _scheduler.Yield(cancellationToken);
            await using (handedBack.ConfigureAwait(false))
            {
                return await signaler.Await(executionId, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            signaler.Deregister(executionId);
        }
    }

    [RunsToCompletion("A caller that goes away must not stop a start half way")]
    [ReturnsResultCodes(20806, 20826, 91010)]
    [ReturnsResultCodeRange(20000, 20805)]
    [ReturnsResultCodeRange(20807, 20825)]
    [ReturnsResultCodeRange(20827, 91009)]
    [ReturnsResultCodeRange(91011, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> Queue(PipelineStart start, IPipelineImplementationConfiguration pipeline, PipelineExecutionRequest request)
    {
        var executionId = request.ExecutionId;
        var signaler = start.AwaitCompletion ? _signaler : null;
        signaler?.Register(executionId);

        var enqueued = await Enqueue(pipeline, request).ConfigureAwait(false);
        if (!enqueued.IsAccepted)
            return await TakeBack(signaler, pipeline, executionId, enqueued.Code, enqueued.Reason).ConfigureAwait(false);

        if (request.HeldUntil is { } due)
            PipelineRunStartLog<QueuedPipelineRunner>.RunHeldUntilDue(_logger, pipeline.Name, executionId, start.TriggerSource, due);
        else if (start.ParentExecutionId is { } parent)
            PipelineRunStartLog<QueuedPipelineRunner>.RunStarted(_logger, pipeline.Name, executionId, parent, start.TriggerSource);
        else
            PipelineRunStartLog<QueuedPipelineRunner>.RunQueued(_logger, pipeline.Name, executionId, start.TriggerSource);

        return Result<Guid>.Succeeded(executionId);
    }

    // An exception is a refusal: the run was not taken.
    [RunsToCompletion("A run announced as triggered is put on the queue or refused, whatever the caller does")]
    private async Task<PipelineEnqueueResult> Enqueue(IPipelineImplementationConfiguration pipeline, PipelineExecutionRequest request)
    {
        try
        {
            await _broadcaster.BroadcastRunStatus(pipeline, request.ExecutionId, "Triggered", cancellationToken: CancellationToken.None).ConfigureAwait(false);
            return await _queue.Enqueue(request, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return new PipelineEnqueueResult(false, "PipelineRunRefused", ex.Message);
        }
    }

    // A run that could not be taken back still starts, so its caller is told it started and may await it.
    [RunsToCompletion("The run is not started; a stop would leave its stored record open.")]
    [ReturnsResultCodes(20806, 20826, 91010)]
    [ReturnsResultCodeRange(20000, 20805)]
    [ReturnsResultCodeRange(20807, 20825)]
    [ReturnsResultCodeRange(20827, 91009)]
    [ReturnsResultCodeRange(91011, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> TakeBack(
        IExecutionCompletionSignaler? signaler, IPipelineImplementationConfiguration pipeline, Guid executionId, string code, string reason)
    {
        var refused = await _opening.Refuse(
            executionId,
            code,
            Failure.From(
                // Only a full or stopped queue writes its reason for the caller; any other can hold the text of a fault.
                string.Equals(code, PipelineEnqueueResult.QueueFullCode, StringComparison.Ordinal) || string.Equals(code, PipelineEnqueueResult.ServerBusyCode, StringComparison.Ordinal)
                    ? PipelineRunStartLog<QueuedPipelineRunner>.RunNotTaken(_logger, pipeline.Name, executionId, reason)
                    : PipelineRunStartLog<QueuedPipelineRunner>.RunNotTakenForAFault(_logger, pipeline.Name, executionId, reason))).ConfigureAwait(false);
        if (refused.IsSuccess)
            return Result<Guid>.Succeeded(executionId);

        signaler?.Deregister(executionId);
        return refused.PassUp<Guid>();
    }

    // A run whose caller opened its execution, judged it and recorded what it was given: only the queue is left. A refusal is the caller's to answer
    // (a trigger tells a full queue from stopped runs, an approval keeps the request for the next decision), so the item is left as it is.
    [ReturnsResultCodes(20807, 90830)]
    [ReturnsResultCodeRange(150830, 150831)]
    private async Task<Result<Guid>> QueueOpened(PipelineStart start, IPipelineImplementationConfiguration pipeline, PipelineStartOpened opened, CancellationToken ct)
    {
        var executionId = opened.ExecutionId;
        if (start.AwaitCompletion && _signaler is null)
            return Failure.From(PipelineRunStartLog<QueuedPipelineRunner>.CompletionNotAwaitable(_logger, pipeline.Name));

        var signaler = start.AwaitCompletion ? _signaler : null;
        signaler?.Register(executionId);

        var heldUntil = _scheduler.HeldUntilDue(start.DueAt);
        var enqueued = await _queue.Enqueue(
            PipelineRunOpening.RequestOf(start, pipeline, executionId, opened.ResolvedParameters, start.TimeoutSeconds, maxSteps: null, givenParameters: null, heldUntil: heldUntil), ct)
            .ConfigureAwait(false);
        if (enqueued.IsAccepted)
        {
            if (heldUntil is { } due)
                PipelineRunStartLog<QueuedPipelineRunner>.RunHeldUntilDue(_logger, pipeline.Name, executionId, start.TriggerSource, due);
            else
                PipelineRunStartLog<QueuedPipelineRunner>.OpenedRunQueued(_logger, pipeline.Name, executionId, start.TriggerSource);
            return Result<Guid>.Succeeded(executionId);
        }

        signaler?.Deregister(executionId);
        PipelineRunStartLog<QueuedPipelineRunner>.OpenedRunNotQueued(_logger, pipeline.Name, executionId, enqueued.Code);
        return Failure.From(OpenedRefusal(enqueued));
    }

    /// <summary>
    /// Reads back the queue's refusal of a run whose caller opened its execution (FDW-6131), so the caller answers it as it answered the queue: a full
    /// queue, stopped runs, a refusal the queue could not record.
    /// </summary>
    /// <param name="started">What <see cref="Start"/> answered.</param>
    /// <param name="refusal">The queue's refusal, with its code and reason; none when the start was not refused by the queue.</param>
    /// <returns><see langword="true"/> when the start was refused by the queue.</returns>
    public static bool IsQueueRefusal(Result started, [NotNullWhen(true)] out PipelineEnqueueResult? refusal)
    {
        refusal = started.FirstFailureMessage() is { } failure ? RefusalOf(failure) : null;
        return refusal is not null;
    }

    // Each reason the queue gives is its own coded refusal, so a caller tells them apart by the number and never by the text; the text is the queue's reason.
    [ReturnsResultCodes(90830)]
    [ReturnsResultCodeRange(150830, 150831)]
    private IGenericMessage OpenedRefusal(PipelineEnqueueResult enqueued) =>
        string.Equals(enqueued.Code, PipelineEnqueueResult.QueueFullCode, StringComparison.Ordinal)
            ? PipelineRunStartLog<QueuedPipelineRunner>.OpenedRunQueueFull(_logger, enqueued.Reason)
            : string.Equals(enqueued.Code, PipelineEnqueueResult.ServerBusyCode, StringComparison.Ordinal)
                ? PipelineRunStartLog<QueuedPipelineRunner>.OpenedRunStopped(_logger, enqueued.Reason)
                : PipelineRunStartLog<QueuedPipelineRunner>.OpenedRunRefusalNotRecorded(_logger, enqueued.Reason);

    // The numbers are the EventIds of the three refusals above (PipelineRunStartLog); QueuedRuns.feature (Fdw.Services.Etl.Tests) reads each back through a real start.
    // A number no QueueRefusal holds is not a refusal of the queue.
    private static PipelineEnqueueResult? RefusalOf(FailureMessage failure) =>
        ReferenceEquals(QueueRefusals.ByNumber(failure.Number), QueueRefusals.NotFound) ? null : QueueRefusals.ByNumber(failure.Number).Refusal(failure.Message.Message);

}
