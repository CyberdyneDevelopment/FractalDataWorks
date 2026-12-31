using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution.Claims;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>Starts the cut-off runs whose restart limit could not be read at host start, every <c>PipelineRunClaimRenewalSeconds</c> until none is left (FDW-10818).</summary>
internal sealed class PipelineCutOffRunRetry
{
    private readonly StoredRunsAtStart _storedRuns;
    private readonly PipelineRunsInHand _inHand;
    private readonly IServiceScopeFactory _scopes;
    private readonly Func<PipelineExecutionRequest, CancellationToken, Task<Task>> _start;
    private readonly ILogger<PipelineCutOffRunRetry> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineCutOffRunRetry"/> class.</summary>
    /// <param name="storedRuns">The runs taken up at host start.</param>
    /// <param name="inHand">The runs in hand.</param>
    /// <param name="scopes">The scope factory.</param>
    /// <param name="start">Starts a run and returns its work.</param>
    /// <param name="logger">The logger.</param>
    public PipelineCutOffRunRetry(
        StoredRunsAtStart storedRuns, PipelineRunsInHand inHand, IServiceScopeFactory scopes, Func<PipelineExecutionRequest, CancellationToken, Task<Task>> start, ILogger<PipelineCutOffRunRetry>? logger = null)
    {
        _storedRuns = storedRuns;
        _inHand = inHand;
        _scopes = scopes;
        _start = start;
        _logger = logger ?? NullLogger<PipelineCutOffRunRetry>.Instance;
    }

    /// <summary>Makes a pass at each interval while cut-off runs are left.</summary>
    /// <param name="stoppingToken">The host's stopping token.</param>
    /// <returns>The work of the runs it started.</returns>
    public async Task<IReadOnlyList<Task>> Run(CancellationToken stoppingToken = default)
    {
        List<Task> running = [];
        if (!_storedRuns.HasCutOffRunsLeft)
        {
            return running;
        }

        try
        {
            using var scope = _scopes.CreateScope();
            var time = scope.ServiceProvider.GetRequiredService<TimeProvider>();
            var interval = TimeSpan.FromSeconds(scope.ServiceProvider.GetRequiredService<PipelineRunClaimSettingsHolder>().Settings.RenewalSeconds);
            while (_storedRuns.HasCutOffRunsLeft)
            {
                await Task.Delay(interval, time, stoppingToken).ConfigureAwait(false);
                await Pass(running, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping: the runs left keep their stored requests for the next start.
        }

        return running;
    }

    private async Task Pass(List<Task> running, CancellationToken stoppingToken)
    {
        try
        {
            var again = await _storedRuns.LookAgain(stoppingToken).ConfigureAwait(false);
            if (!again.HasSucceeded(out var requests) || requests is null)
            {
                // A pass has no caller, and the runs stay for the next one.
                again.PassUp().LogAndEnd(reason => PipelineRunRecoveryLog<PipelineCutOffRunRetry>.StoredRunsNotRead(_logger, reason.Message));
                return;
            }

            foreach (var request in requests)
            {
                await Start(request, running, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            // An exception here would end the passes.
            PipelineRunRecoveryLog<PipelineCutOffRunRetry>.StoredRunsNotRead(_logger, ex.Message);
        }
    }

    // The service that starts stored runs may have started the new run already.
    private async Task Start(PipelineExecutionRequest request, List<Task> running, CancellationToken stoppingToken)
    {
        if (!_inHand.Begin(request.ExecutionId))
        {
            return;
        }

        try
        {
            running.Add(await _start(request, stoppingToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            _inHand.GiveBack(request.ExecutionId);
            PipelineRunRecoveryLog<PipelineCutOffRunRetry>.StoredRunNotStarted(_logger, request.ExecutionId, request.PipelineName, ex.Message);
        }
    }
}
