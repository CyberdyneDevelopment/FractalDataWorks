using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Channel-based bounded queue for pipeline execution requests.
/// Provides backpressure by returning false when the queue is full.
/// </summary>
/// <remarks>
/// Why the full mode is Wait: the channel writer's TryWrite answers false for a full channel only in that mode. In DropWrite mode it
/// discards the new item and answers true, so the caller is told a trigger was queued that never was and no trigger endpoint ever reaches
/// its queue-full answer. Nothing here waits: Enqueue only calls TryWrite.
/// <para>
/// Why the request is recorded here (FDW-3216): every way a run is accepted ends in this one call, so a run the host takes up again after a restart
/// has its request on its record whichever way it came. The request is recorded before it is taken, so a run is never in the queue without a record of it.
/// </para>
/// </remarks>
public sealed class PipelineExecutionQueue : IPipelineExecutionQueue
{
    private Channel<PipelineExecutionRequest>? _channel;
    private int _capacity;
    private readonly IPipelineRunRequestStore _store;
    private readonly IPipelineRunStopCheck _stops;
    private readonly PipelineRunsInHand _inHand;
    private readonly ILogger<PipelineExecutionQueue> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="PipelineExecutionQueue"/> with the specified capacity.
    /// </summary>
    /// <param name="capacity">
    /// Maximum number of pending execution requests: the setting <see cref="SettingDefinitions.MaxQueuedPipelineTriggers"/> (FDW-3155).
    /// It bounds memory against request storms. There is no default; it is at least one.
    /// </param>
    /// <param name="store">Records the request of each run the queue takes.</param>
    /// <param name="stops">Says whether an evaluation on waiting runs that stops new runs fires for a run that arrives (FDW-3161).</param>
    /// <param name="logger">The logger a dropped trigger is written to.</param>
    public PipelineExecutionQueue(int capacity, IPipelineRunRequestStore store, IPipelineRunStopCheck stops, ILogger<PipelineExecutionQueue>? logger = null)
        : this(store, stops, logger)
    {
        Open(capacity);
    }

    /// <summary>
    /// Initializes a new instance of <see cref="PipelineExecutionQueue"/> that is not open: it takes no request until <see cref="Open(IServiceScopeFactory, CancellationToken)"/> has read its size (FDW-9102).
    /// </summary>
    /// <param name="store">Records the request of each run the queue takes.</param>
    /// <param name="stops">Says whether an evaluation on waiting runs that stops new runs fires for a run that arrives (FDW-3161).</param>
    /// <param name="logger">The logger a dropped trigger is written to.</param>
    public PipelineExecutionQueue(IPipelineRunRequestStore store, IPipelineRunStopCheck stops, ILogger<PipelineExecutionQueue>? logger = null)
        : this(store, stops, new PipelineRunsInHand(), logger)
    {
    }

    internal PipelineExecutionQueue(IPipelineRunRequestStore store, IPipelineRunStopCheck stops, PipelineRunsInHand inHand, ILogger<PipelineExecutionQueue>? logger = null)
    {
        _inHand = inHand;
        _store = store;
        _stops = stops;
        _logger = logger ?? NullLogger<PipelineExecutionQueue>.Instance;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A request that cannot be recorded throws: answering that the queue is full would tell the caller something that is not why the run was not taken. So does a
    /// evaluation configuration that cannot be read: a server whose evaluations are stated wrongly does not take runs it cannot judge. A request the full queue refuses
    /// is forgotten before the answer, so a restart does not start it; one that cannot be forgotten is answered <see cref="PipelineEnqueueResult.NotForgotten(Result)"/>.
    /// </remarks>
    public async ValueTask<PipelineEnqueueResult> Enqueue(
        PipelineExecutionRequest request,
        CancellationToken cancellationToken = default)
    {
        var channel = _channel;
        if (channel is null)
        {
            throw new InvalidOperationException(PipelineRunSchedulerLog<PipelineExecutionQueue>.QueueNotOpen(_logger, request.PipelineName, SettingDefinitions.MaxQueuedPipelineTriggers).Message);
        }

        var stop = await _stops.Check(request, cancellationToken).ConfigureAwait(false);
        if (!stop.HasSucceeded(out var stopValue) || stopValue is null)
        {
            throw new InvalidOperationException(string.Concat(stop.CurrentMessage), new UnsuccessfulResultException(stop.PassUp()));
        }

        if (stopValue.IsStopped)
        {
            return PipelineEnqueueResult.Stopped(stopValue.Reason);
        }

        if (!_inHand.Begin(request.ExecutionId))
        {
            PipelineRunRecoveryLog<PipelineExecutionQueue>.RunInHandAlready(_logger, request.ExecutionId, request.PipelineName);
            return PipelineEnqueueResult.Accepted;
        }

        var taken = false;
        try
        {
            var answer = await Take(channel, request, cancellationToken).ConfigureAwait(false);
            taken = answer.IsAccepted;
            return answer;
        }
        finally
        {
            if (!taken)
            {
                _inHand.GiveBack(request.ExecutionId);
            }
        }
    }

    private async Task<PipelineEnqueueResult> Take(Channel<PipelineExecutionRequest> channel, PipelineExecutionRequest request, CancellationToken cancellationToken)
    {
        if (!request.IsStored)
        {
            var recorded = await _store.Record(request, cancellationToken).ConfigureAwait(false);
            if (recorded.IsCancelled)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            if (recorded.IsFailure)
            {
                throw new InvalidOperationException(string.Concat(recorded.CurrentMessage), new UnsuccessfulResultException(recorded));
            }
        }

        if (channel.Writer.TryWrite(request.IsStored ? request : request.AsStored(request.RunMode, request.StartsOnLiveCopy)))
        {
            return PipelineEnqueueResult.Accepted;
        }

        PipelineRunSchedulerLog<PipelineExecutionQueue>.TriggerDropped(_logger, _capacity, SettingDefinitions.MaxQueuedPipelineTriggers, request.PipelineName);

        // A stored request is the caller's to take back.
        if (request.IsStored)
        {
            return PipelineEnqueueResult.Full($"The queue of pipeline triggers holds {_capacity} and is full");
        }

        // A trigger the queue refuses is not started later (FDW-4277): its stored request would be found at the next host start and run. One that cannot be forgotten
        // is a coded refusal the trigger closes the run's record on, which makes the stored request stale, instead of an answer that the queue is plainly full.
        var forgotten = await _store.Forget(request.ExecutionId, cancellationToken).ConfigureAwait(false);
        if (!forgotten.IsSuccess)
        {
            return PipelineEnqueueResult.NotForgotten(
                forgotten.Caused(PipelineRunSchedulerLog<PipelineExecutionQueue>.RefusedRequestNotForgotten(_logger, request.PipelineName, forgotten.CurrentMessage)));
        }

        return PipelineEnqueueResult.Full($"The queue of pipeline triggers holds {_capacity} and is full");
    }

    /// <summary>
    /// Builds the queue the host starts with, not open: its size is the setting <see cref="SettingDefinitions.MaxQueuedPipelineTriggers"/>, which is read when the host starts
    /// (<see cref="Open(IServiceScopeFactory, CancellationToken)"/>), since a singleton factory cannot await the read (FDW-9102).
    /// </summary>
    /// <param name="services">The host's services.</param>
    /// <returns>The queue, which takes no request until it is opened.</returns>
    public static PipelineExecutionQueue Create(IServiceProvider services) =>
        new(services.GetRequiredService<IPipelineRunRequestStore>(), services.GetRequiredService<IPipelineRunStopCheck>(), services.GetRequiredService<PipelineRunsInHand>(),
            services.GetRequiredService<ILoggerFactory>().CreateLogger<PipelineExecutionQueue>());

    /// <summary>
    /// Opens the queue with the number the setting <see cref="SettingDefinitions.MaxQueuedPipelineTriggers"/> gives, read for the host under the system context, since no request is
    /// in flight when the host starts. A queue that is already open is left as it is and the setting is not read again.
    /// </summary>
    /// <param name="scopes">Makes the scope the setting is read in.</param>
    /// <param name="cancellationToken">The host's start token.</param>
    /// <returns>Success, or the failure naming the setting when it cannot be read or is not positive; the host does not start without it.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Open(IServiceScopeFactory scopes, CancellationToken cancellationToken = default)
    {
        if (_channel is not null)
        {
            return Result.Succeeded();
        }

        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var accessor = scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>();
            if (accessor.Current is null)
            {
                accessor.Current = new SystemAuthenticationContext();
            }

            var capacity = await PipelineTriggerQueueLimit.Read(scope.ServiceProvider.GetRequiredService<IEffectiveSettingsProvider>(), _logger, cancellationToken).ConfigureAwait(false);
            if (!capacity.HasSucceeded(out var capacityValue))
            {
                return capacity.PassUp();
            }

            Open(capacityValue);
            return Result.Succeeded();
        }
    }

    // The channel is made once: the first caller to open the queue keeps its size.
    private void Open(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        var opened = Channel.CreateBounded<PipelineExecutionRequest>(
            new BoundedChannelOptions(capacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = false,
                SingleWriter = false
            });
        if (Interlocked.CompareExchange(ref _channel, opened, null) is null)
        {
            _capacity = capacity;
        }
    }

    /// <summary>Gets the runs in hand.</summary>
    internal PipelineRunsInHand InHand => _inHand;

    /// <summary>
    /// Gets the channel reader for the background service to consume from.
    /// Why internal: only PipelineExecutionBackgroundService (same assembly) reads from the
    /// channel. Endpoints should never read from the queue directly.
    /// </summary>
    internal ChannelReader<PipelineExecutionRequest> Reader => _channel?.Reader ?? throw new InvalidOperationException("The queue is read before it is opened.");
}
