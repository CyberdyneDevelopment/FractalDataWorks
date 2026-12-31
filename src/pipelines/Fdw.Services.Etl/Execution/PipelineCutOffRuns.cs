using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Decides what happens to the runs that were running when the ETL host stopped (FDW-3236): a run is started again as a new run, up to the number of
/// times the setting <see cref="SettingDefinitions.MaxPipelineRunRestarts"/> gives, and is otherwise closed as Interrupted with the reason it is not. The
/// setting has no default in code: while it is not set, no cut-off run is started again, and each is closed naming the setting. When it cannot be read, no run is closed or started (FDW-10818).
/// </summary>
internal sealed class PipelineCutOffRuns
{
    private readonly IPipelineRunRequestStore _store;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<StoredRunsAtStart> _logger;

    public PipelineCutOffRuns(IPipelineRunRequestStore store, IServiceScopeFactory scopes, ILogger<StoredRunsAtStart>? logger = null)
    {
        _store = store;
        _scopes = scopes;
        _logger = logger ?? NullLogger<StoredRunsAtStart>.Instance;
    }

    /// <summary>Starts again the cut-off runs the limit allows and closes the others.</summary>
    /// <param name="runs">The runs that were running when the host stopped, oldest first.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The requests of the new runs, to queue in this order; or the failed read of the limit, with every run left as it was.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<PipelineExecutionRequest>>> StartAgain(IReadOnlyList<InterruptedRun> runs, CancellationToken cancellationToken)
    {
        if (runs.Count == 0)
        {
            return Result<IReadOnlyList<PipelineExecutionRequest>>.Succeeded([]);
        }

        var read = await ReadLimit(cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
        {
            return read.PassUp<IReadOnlyList<PipelineExecutionRequest>>();
        }

        if (!read.HasSucceeded(out var stated) || stated is null)
        {
            return read.Caused(PipelineRunRecoveryLog<StoredRunsAtStart>.RestartLimitNotRead(_logger, SettingDefinitions.MaxPipelineRunRestarts, runs.Count, read.CurrentMessage))
                .PassUp<IReadOnlyList<PipelineExecutionRequest>>();
        }

        var isSet = stated.TryGetValue(out var limit);
        if (!isSet)
        {
            PipelineRunRecoveryLog<StoredRunsAtStart>.RestartLimitMissing(_logger, SettingDefinitions.MaxPipelineRunRestarts);
        }

        var started = new List<PipelineExecutionRequest>();
        foreach (var run in runs)
        {
            if (!isSet)
            {
                await GiveUp(
                    run, $"the setting {SettingDefinitions.MaxPipelineRunRestarts} is not set, so no cut-off run is started again and it is left Interrupted", cancellationToken)
                    .ConfigureAwait(false);
            }
            else if (limit == 0)
            {
                await GiveUp(
                    run, $"the setting {SettingDefinitions.MaxPipelineRunRestarts} is 0: a cut-off run is left Interrupted and is not started again", cancellationToken)
                    .ConfigureAwait(false);
            }
            else if (run.Restarts >= limit)
            {
                await GiveUp(
                    run, $"it was already started again {run.Restarts} times, the number the setting {SettingDefinitions.MaxPipelineRunRestarts} gives", cancellationToken)
                    .ConfigureAwait(false);
            }
            else if (await StartAgain(run, limit, cancellationToken).ConfigureAwait(false) is { } again)
            {
                started.Add(again);
            }
        }

        return Result<IReadOnlyList<PipelineExecutionRequest>>.Succeeded(started);
    }

    // The request of the new run; none when the run was given up or could not be started again.
    private async Task<PipelineExecutionRequest?> StartAgain(InterruptedRun run, int limit, CancellationToken cancellationToken)
    {
        var loads = await _store.CommittedLoads(run, cancellationToken).ConfigureAwait(false);
        if (!loads.HasSucceeded(out var loadsValue) || loadsValue is null)
        {
            await GiveUp(
                run, loads.PassUp(), "what its destinations had committed could not be read, so it is not known whether starting it again would load rows twice", cancellationToken).ConfigureAwait(false);
            return null;
        }

        if (RepeatRefusal(loadsValue) is { } refusal)
        {
            await GiveUp(run, refusal, cancellationToken).ConfigureAwait(false);
            return null;
        }

        var again = await _store.StartAgain(run, cancellationToken).ConfigureAwait(false);
        if (!again.HasSucceeded(out var againValue) || againValue is null)
        {
            // The start of a host has no caller, and one run that cannot be started again must not stop the others.
            again.PassUp().LogAndEnd(reason => PipelineRunRecoveryLog<StoredRunsAtStart>.RunNotStartedAgain(_logger, run.Request.ExecutionId, run.Request.PipelineName, reason.Message));
            return null;
        }

        PipelineRunRecoveryLog<StoredRunsAtStart>.RunStartedAgain(_logger, run.Request.ExecutionId, run.Request.PipelineName, againValue.ExecutionId, run.Restarts + 1, limit);
        return againValue;
    }

    // Why a retry is refused when a destination committed rows and its load would add them again (FDW-3840): the new run starts at the beginning of the pipeline. A load that
    // empties its target first, or whose kind repeats to the same result (an upsert, an update, a delete), is started again. When the records of the run cannot be read it is not
    // known what was committed, and the run is not started again either: nothing is assumed. None when the run may be started again.
    private static string? RepeatRefusal(IReadOnlyList<CommittedLoad> loads)
    {
        var adds = loads.Where(load => !load.RepeatsToSameResult).ToList();
        return adds.Count == 0
            ? null
            : string.Join("; ", adds.Select(load => $"destination '{load.Destination}' had committed {load.RowsCommitted} row(s) and its load is not known to repeat to the same result"))
                + ", so starting it again would load them twice";
    }

    // The limit is read for the host under the system context, as the trigger queue's capacity is, since no request is in flight when the host starts.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<StatedSetting<int>>> ReadLimit(CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>();
        if (accessor.Current is null)
        {
            accessor.Current = new SystemAuthenticationContext();
        }

        return await PipelineRunRestartLimit.ReadStated(scope.ServiceProvider.GetRequiredService<IEffectiveSettingsProvider>(), cancellationToken).ConfigureAwait(false);
    }

    private Task GiveUp(InterruptedRun run, Result refused, string because, CancellationToken cancellationToken) =>
        GiveUp(run, $"{because}: {FailureRecordText.Of(refused)}", cancellationToken);

    private async Task GiveUp(InterruptedRun run, string reason, CancellationToken cancellationToken)
    {
        PipelineRunRecoveryLog<StoredRunsAtStart>.RunNotStartedAgain(_logger, run.Request.ExecutionId, run.Request.PipelineName, reason);
        _ = await _store.GiveUp(run, $"The server stopped while the run was running; it is not started again: {reason}", cancellationToken).ConfigureAwait(false);
    }
}
