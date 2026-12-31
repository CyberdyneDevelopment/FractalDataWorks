using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>Keeps the stop of a running run in its record, beside the work of the run (FDW-10521).</summary>
internal sealed class PipelineRunStopKeeper : IAsyncDisposable
{
    private readonly IServiceScopeFactory _scopes;
    private readonly PipelineRunHandle _run;
    private readonly Func<PipelineRunStop> _stop;
    private readonly ILogger<PipelineRunStopKeeper> _logger;
    private readonly SemaphoreSlim _wake = new(0);
    private readonly SemaphoreSlim _ended = new(0, 1);
    private readonly CancellationTokenRegistration _stopAsked;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunStopKeeper"/> class.</summary>
    /// <param name="scopes">The scope factory.</param>
    /// <param name="run">The run.</param>
    /// <param name="stop">Reads the stop of the run.</param>
    /// <param name="logger">The logger.</param>
    public PipelineRunStopKeeper(IServiceScopeFactory scopes, PipelineRunHandle run, Func<PipelineRunStop> stop, ILogger<PipelineRunStopKeeper> logger)
    {
        _scopes = scopes;
        _run = run;
        _stop = stop;
        _logger = logger;
        _stopAsked = run.StopAsked.Register(() => _wake.Release());
        _ = Keep();
    }

    /// <summary>Ends with the work of the run, once a stop that was made is written.</summary>
    /// <returns>A task that completes then.</returns>
    public async ValueTask DisposeAsync()
    {
        _ = _wake.Release();
        await _ended.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        await _stopAsked.DisposeAsync().ConfigureAwait(false);
        _wake.Dispose();
        _ended.Dispose();
    }

    [RunsToCompletion("The record tells the next start why the run stopped; a stop would leave it missing.")]
    private async Task Keep()
    {
        try
        {
            await _wake.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            if (!_run.StopAsked.IsCancellationRequested)
            {
                return;
            }

            var scope = _scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var kept = await PipelineRunStopRecord.Write(
                    scope.ServiceProvider.GetRequiredService<IExecutionTracker>(), _run.ExecutionId, _stop(), CancellationToken.None).ConfigureAwait(false);
                if (!kept.IsSuccess)
                {
                    // The run is stopping already; the record only tells the next start why.
                    kept.LogAndEnd(reason => PipelineRunRecoveryLog<PipelineRunStopKeeper>.StopNotKept(_logger, _run.ExecutionId, reason.Message));
                }
            }
        }
        catch (Exception ex)
        {
            PipelineRunRecoveryLog<PipelineRunStopKeeper>.StopNotKept(_logger, _run.ExecutionId, ex.Message);
        }
        finally
        {
            _ = _ended.Release();
        }
    }
}
