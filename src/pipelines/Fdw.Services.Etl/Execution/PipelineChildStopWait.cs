using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>The time a stopped run waits for the runs it started, all of them together (FDW-10512).</summary>
/// <param name="settings">The settings.</param>
/// <param name="logger">The logger.</param>
internal sealed class PipelineChildStopWait(IEffectiveSettingsProvider settings, ILogger<PipelineChildStopWait> logger)
{
    private readonly Stopwatch _waited = new();
    private TimeSpan _limit;

    /// <summary>Waits for a run to end. The time counts from the first wait.</summary>
    /// <param name="over">The token that is cancelled when the run is over.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the run ended in the time.</returns>
    public async Task<bool> Ends(CancellationToken over, CancellationToken cancellationToken)
    {
        if (!_waited.IsRunning)
        {
            _waited.Start();
            _limit = await Limit(cancellationToken).ConfigureAwait(false);
        }

        var left = _limit - _waited.Elapsed;
        if (left <= TimeSpan.Zero)
        {
            return over.IsCancellationRequested;
        }

        using var ended = new SemaphoreSlim(0, 1);
        using var registration = over.Register(() => ended.Release());
        return await ended.WaitAsync(left, cancellationToken).ConfigureAwait(false) || over.IsCancellationRequested;
    }

    // A time that is not set is no wait: a stopped run ends whatever the runs it started do.
    private async Task<TimeSpan> Limit(CancellationToken cancellationToken)
    {
        var read = await settings.Read<int>(SettingDefinitions.PipelineChildStopWaitSeconds, null, null, cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        if (read.IsFailure)
        {
            // The parent is being closed whatever the runs it started do; without the time there is no wait.
            read.LogAndEnd(reason => PipelineRunRecoveryLog<PipelineChildStopWait>.ChildStopWaitUnread(logger, SettingDefinitions.PipelineChildStopWaitSeconds, reason.Message));
            return TimeSpan.Zero;
        }

        if (read.HasSucceeded(out var stated) && stated is not null && stated.TryGetValue(out var seconds) && seconds > 0)
        {
            return TimeSpan.FromSeconds(seconds);
        }

        PipelineRunRecoveryLog<PipelineChildStopWait>.ChildStopWaitNotSet(logger, SettingDefinitions.PipelineChildStopWaitSeconds);
        return TimeSpan.Zero;
    }
}
