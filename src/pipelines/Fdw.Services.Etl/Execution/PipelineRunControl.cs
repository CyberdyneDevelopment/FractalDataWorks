using System;
using System.Collections.Concurrent;
using System.Threading;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Etl.Evaluations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The pipeline runs this host holds, by execution id, and the means to stop, pause and resume them (FDW-2950).
/// </summary>
/// <remarks>
/// A run is held from the moment the worker queues it with the scheduler until it ends, so a cancel reaches a run that is still
/// waiting for its turn as well as one that is running. A paused run keeps its place: it keeps the server and tenant slots and the
/// tables it claimed, because the scheduler gives a place back only when the run ends.
/// </remarks>
public sealed class PipelineRunControl : IExecutionRunHolder
{
    private readonly ConcurrentDictionary<Guid, PipelineRunHandle> _runs = new();
    private readonly ILogger<PipelineRunControl> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunControl"/> class.</summary>
    public PipelineRunControl(ILogger<PipelineRunControl>? logger = null)
    {
        _logger = logger ?? NullLogger<PipelineRunControl>.Instance;
    }

    /// <summary>Holds a run until its handle is disposed.</summary>
    /// <param name="executionId">The execution row's id.</param>
    /// <param name="stoppingToken">The host's shutdown token, which also ends the run.</param>
    /// <returns>The run's handle.</returns>
    public PipelineRunHandle Register(Guid executionId, CancellationToken stoppingToken)
    {
        var handle = new PipelineRunHandle(executionId, _runs, stoppingToken);
        _runs[executionId] = handle;
        return handle;
    }

    /// <inheritdoc/>
    public bool Holds(Guid executionId) => _runs.ContainsKey(executionId);

    /// <inheritdoc />
    [ReturnsResultCodes(40994, 40997)]
    public Result Cancel(Guid executionId)
    {
        if (!_runs.TryGetValue(executionId, out var run))
        {
            return Failure.From(PipelineRunControlLog<PipelineRunControl>.RunNotHeld(_logger, executionId, "stop"));
        }

        try
        {
            run.Cancel();
        }
        catch (ObjectDisposedException ex)
        {
            return Failure.From(PipelineRunControlLog<PipelineRunControl>.RunEndedWhileTold(_logger, ex, executionId, "stop"));
        }

        PipelineRunControlLog<PipelineRunControl>.CancelRequested(_logger, executionId);
        return Result.Succeeded();
    }

    /// <summary>
    /// Stops a run because an evaluation fired (FDW-3865). The run ends the way a cancelled one does (FDW-3784): its records close Cancelled, with the code
    /// <c>EvaluationStopped</c> and the reason as the run's message. A run that is already ending is left as it is, and the stop succeeds without changing it.
    /// </summary>
    /// <param name="executionId">The run.</param>
    /// <param name="reason">Why the evaluation stopped it.</param>
    /// <returns>Success, or a failure when the host does not hold the run.</returns>
    [ReturnsResultCodes(40994, 40997)]
    public Result StopForEvaluation(Guid executionId, string reason)
    {
        if (!_runs.TryGetValue(executionId, out var run))
        {
            return Failure.From(PipelineRunControlLog<PipelineRunControl>.RunNotHeld(_logger, executionId, "stop for an evaluation"));
        }

        try
        {
            if (run.StopForEvaluation(reason))
            {
                RunEvaluationLog<PipelineRunControl>.RunStoppedByEvaluation(_logger, executionId, reason);
            }
        }
        catch (ObjectDisposedException ex)
        {
            return Failure.From(PipelineRunControlLog<PipelineRunControl>.RunEndedWhileTold(_logger, ex, executionId, "stop for an evaluation"));
        }

        return Result.Succeeded();
    }

    /// <summary>Stops a run with its parent run.</summary>
    /// <param name="executionId">The run.</param>
    /// <param name="reason">The reason.</param>
    /// <param name="keepsHostStop">Whether a run the host is stopping already ends as the host ends it.</param>
    /// <param name="over">The token that is cancelled when the run is over.</param>
    /// <returns><see langword="true"/> when the host holds the run.</returns>
    internal bool TryStopWithParent(Guid executionId, string reason, bool keepsHostStop, out CancellationToken over)
    {
        if (!_runs.TryGetValue(executionId, out var run))
        {
            over = CancellationToken.None;
            return false;
        }

        try
        {
            if (!(keepsHostStop && run.StopsWithHost) && run.StopWithParent(reason))
            {
                PipelineRunControlLog<PipelineRunControl>.CancelRequested(_logger, executionId);
            }
        }
        catch (ObjectDisposedException ex)
        {
            PipelineRunControlLog<PipelineRunControl>.RunEndedWhileTold(_logger, ex, executionId, "stop with its parent run");
        }

        over = run.Over;
        return true;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(40994, 40995)]
    public Result Pause(Guid executionId)
    {
        if (!_runs.TryGetValue(executionId, out var run))
        {
            return Failure.From(PipelineRunControlLog<PipelineRunControl>.RunNotHeld(_logger, executionId, "pause"));
        }

        if (!run.Gate.Pause())
        {
            return Failure.From(PipelineRunControlLog<PipelineRunControl>.AlreadyPaused(_logger, executionId));
        }

        PipelineRunControlLog<PipelineRunControl>.PauseRequested(_logger, executionId);
        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodes(40994, 40996)]
    public Result Resume(Guid executionId)
    {
        if (!_runs.TryGetValue(executionId, out var run))
        {
            return Failure.From(PipelineRunControlLog<PipelineRunControl>.RunNotHeld(_logger, executionId, "resume"));
        }

        if (!run.Gate.Resume())
        {
            return Failure.From(PipelineRunControlLog<PipelineRunControl>.NotPaused(_logger, executionId));
        }

        PipelineRunControlLog<PipelineRunControl>.ResumeRequested(_logger, executionId);
        return Result.Succeeded();
    }
}
