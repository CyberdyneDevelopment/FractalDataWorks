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
    private readonly ILogger _logger;

    public PipelineCutOffRuns(IPipelineRunRequestStore store, IServiceScopeFactory scopes, ILogger? logger = null)
    {
        _store = store;
        _scopes = scopes;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>Starts again the cut-off runs the limit allows and closes the others.</summary>
    /// <param name="runs">The runs that were running when the host stopped, oldest first.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The requests of the new runs, to queue in this order; or the failed read of the limit, with every run left as it was.</returns>
    public async Task<IGenericResult<IReadOnlyList<PipelineExecutionRequest>>> StartAgain(IReadOnlyList<InterruptedRun> runs, CancellationToken cancellationToken)
    {
        if (runs.Count == 0)
        {
            return GenericResult<IReadOnlyList<PipelineExecutionRequest>>.Success([]);
        }

        var read = await ReadLimit(cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } stated)
        {
            return GenericResult.Caused(read, PipelineRunRecoveryLog.RestartLimitNotRead(_logger, SettingDefinitions.MaxPipelineRunRestarts, runs.Count, read.CurrentMessage))
                .ToNewResult<IReadOnlyList<PipelineExecutionRequest>>();
        }

        var isSet = stated.TryGetValue(out var limit);
        if (!isSet)
        {
            PipelineRunRecoveryLog.RestartLimitMissing(_logger, SettingDefinitions.MaxPipelineRunRestarts);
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
            else if (await RepeatRefusal(run, cancellationToken).ConfigureAwait(false) is { } refusal)
            {
                await GiveUp(run, refusal, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                var again = await _store.StartAgain(run, cancellationToken).ConfigureAwait(false);
                if (again.IsSuccess && again.Value is not null)
                {
                    PipelineRunRecoveryLog.RunStartedAgain(_logger, run.Request.ExecutionId, run.Request.PipelineName, again.Value.ExecutionId, run.Restarts + 1, limit);
                    started.Add(again.Value);
                }
            }
        }

        return GenericResult<IReadOnlyList<PipelineExecutionRequest>>.Success(started);
    }

    // Why a retry is refused when a destination committed rows and its load would add them again (FDW-3840): the new run starts at the beginning of the pipeline. A load that
    // empties its target first, or whose kind repeats to the same result (an upsert, an update, a delete), is started again. When the records of the run cannot be read it is not
    // known what was committed, and the run is not started again either: nothing is assumed. None when the run may be started again.
    private async Task<string?> RepeatRefusal(InterruptedRun run, CancellationToken cancellationToken)
    {
        var loads = await _store.CommittedLoads(run, cancellationToken).ConfigureAwait(false);
        if (loads.IsFailure || loads.Value is null)
        {
            return $"what its destinations had committed could not be read, so it is not known whether starting it again would load rows twice: {loads.CurrentMessage}";
        }

        var adds = loads.Value.Where(load => !load.RepeatsToSameResult).ToList();
        return adds.Count == 0
            ? null
            : string.Join("; ", adds.Select(load => $"destination '{load.Destination}' had committed {load.RowsCommitted} row(s) and its load is not known to repeat to the same result"))
                + ", so starting it again would load them twice";
    }

    // The limit is read for the host under the system context, as the trigger queue's capacity is, since no request is in flight when the host starts.
    private async Task<IGenericResult<StatedSetting<int>>> ReadLimit(CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>();
        if (accessor.Current is null)
        {
            accessor.Current = new SystemAuthenticationContext();
        }

        return await PipelineRunRestartLimit.ReadStated(scope.ServiceProvider.GetRequiredService<IEffectiveSettingsProvider>(), cancellationToken).ConfigureAwait(false);
    }

    private async Task GiveUp(InterruptedRun run, string reason, CancellationToken cancellationToken)
    {
        PipelineRunRecoveryLog.RunNotStartedAgain(_logger, run.Request.ExecutionId, run.Request.PipelineName, reason);
        _ = await _store.GiveUp(run, $"The server stopped while the run was running; it is not started again: {reason}", cancellationToken).ConfigureAwait(false);
    }
}
