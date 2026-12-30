using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Etl.Execution;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// Watches the runs that wait and hands them to the one evaluation evaluator (FDW-3161, FDW-3975). The scheduler tells it each time the waiting runs change; it tells the
/// <see cref="WaitEvaluationReporter"/>, which counts them for each pipeline, schedule and the server and has the evaluator judge the evaluations attached to them. It also
/// answers whether a run that arrives is taken: the levels choose the owner whose evaluations apply and the <see cref="WaitHoldGate"/> asks which HoldNewRuns rules hold.
/// </summary>
/// <remarks>
/// Why a background loop reads the changes: the scheduler calls the observer on the path that queues or ends a run, which must stay fast; only the latest
/// list matters, so a change that arrives while the last one is judged replaces any change waiting behind it.
/// </remarks>
public sealed class WaitEvaluationMonitor : BackgroundService, IPipelineWaitObserver, IPipelineRunStopCheck
{
    private readonly IWaitEvaluationSource _source;
    private readonly WaitHoldGate _gate;
    private readonly WaitEvaluationReporter _reporter;
    private readonly ILogger<WaitEvaluationMonitor> _logger;
    private volatile PipelineRunQueueSnapshot _snapshot = new([], []);
    private readonly Channel<PipelineRunQueueSnapshot> _changes =
        Channel.CreateBounded<PipelineRunQueueSnapshot>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    /// <summary>Initializes a new instance of the <see cref="WaitEvaluationMonitor"/> class.</summary>
    /// <param name="source">Reads the level each owner states.</param>
    /// <param name="gate">Says whether a run that arrives is held.</param>
    /// <param name="reporter">Tells the evaluation evaluator how many runs wait.</param>
    /// <param name="logger">The logger.</param>
    public WaitEvaluationMonitor(IWaitEvaluationSource source, WaitHoldGate gate, WaitEvaluationReporter reporter, ILogger<WaitEvaluationMonitor>? logger = null)
    {
        _source = source;
        _gate = gate;
        _reporter = reporter;
        _logger = logger ?? NullLogger<WaitEvaluationMonitor>.Instance;
    }

    /// <inheritdoc/>
    public void WaitingChanged(PipelineRunQueueSnapshot snapshot)
    {
        _snapshot = snapshot;
        _ = _changes.Writer.TryWrite(snapshot);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PipelineRunStopCheck>> Check(PipelineExecutionRequest request, CancellationToken cancellationToken = default)
    {
        var configuration = await _source.Read(cancellationToken).ConfigureAwait(false);
        if (!configuration.HasSucceeded(out var configurationValue) || configurationValue is null)
        {
            return configuration.PassUp<PipelineRunStopCheck>();
        }

        if (!configurationValue.Pipelines.TryGetValue(request.PipelineName, out var pipeline))
        {
            return Failure.From(WaitEvaluationLog<WaitEvaluationMonitor>.PipelineHasNoLevel(_logger, request.PipelineName));
        }

        WaitEvaluationLayer? schedule = null;
        if (request.ScheduleName is { } scheduleName && !configurationValue.Schedules.TryGetValue(scheduleName, out schedule))
        {
            return Failure.From(WaitEvaluationLog<WaitEvaluationMonitor>.ScheduleHasNoLevel(_logger, scheduleName));
        }

        var owner = WaitEvaluationResolver.Owner(configurationValue.Server, pipeline, schedule, _logger);
        if (!owner.HasSucceeded(out var ownerValue) || ownerValue is null)
        {
            return owner.PassUp<PipelineRunStopCheck>();
        }

        return await _gate.Check(request, ownerValue, _snapshot, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var snapshot in _changes.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            await Evaluate(snapshot, stoppingToken).ConfigureAwait(false);
        }
    }

    /// <summary>Hands the waiting runs in a snapshot to the evaluation evaluator.</summary>
    /// <param name="snapshot">The runs in flight and waiting.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the snapshot has been reported.</returns>
    public Task Evaluate(PipelineRunQueueSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        return _reporter.Report(snapshot, cancellationToken);
    }
}
