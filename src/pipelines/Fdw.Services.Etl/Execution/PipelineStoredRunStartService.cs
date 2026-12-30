using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Etl.Execution.Claims;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>Starts stored runs nobody has started, at host start and every <c>PipelineRunClaimRenewalSeconds</c>, on the live copy only (FDW-10331).</summary>
internal sealed class PipelineStoredRunStartService : BackgroundService
{
    private readonly PipelineStoredRunStarter _starter;
    private readonly PipelineRunClaimSettingsHolder _settings;
    private readonly ISlotRole _role;
    private readonly TimeProvider _time;
    private readonly ILogger<PipelineStoredRunStartService> _logger;
    private long? _liveSince;

    /// <summary>Initializes a new instance of the <see cref="PipelineStoredRunStartService"/> class.</summary>
    /// <param name="starter">Starts the stored runs.</param>
    /// <param name="settings">The claim settings.</param>
    /// <param name="role">The slot role.</param>
    /// <param name="time">The clock.</param>
    /// <param name="logger">The logger.</param>
    public PipelineStoredRunStartService(
        PipelineStoredRunStarter starter, PipelineRunClaimSettingsHolder settings, ISlotRole role, TimeProvider time, ILogger<PipelineStoredRunStartService>? logger = null)
    {
        _starter = starter;
        _settings = settings;
        _role = role;
        _time = time;
        _logger = logger ?? NullLogger<PipelineStoredRunStartService>.Instance;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await Pass(stoppingToken).ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromSeconds(_settings.Settings.RenewalSeconds), _time, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
    }

    /// <summary>Makes one pass, if this copy is live.</summary>
    /// <param name="cancellationToken">The host's stopping token.</param>
    /// <returns>A task that completes with the pass.</returns>
    internal async Task Pass(CancellationToken cancellationToken)
    {
        var mayRun = _role.BackgroundWorkMayRun();
        if (!mayRun.HasSucceeded(out var isLive))
        {
            // A pass has no caller; the slot role has logged why it could not be read.
            _liveSince = null;
            mayRun.LogAndEnd(_ => SlotRoleLog<PipelineStoredRunStartService>.PassSkippedRoleUnknown(_logger, nameof(PipelineStoredRunStartService)));
            return;
        }

        if (!isLive)
        {
            _liveSince = null;
            SlotRoleLog<PipelineStoredRunStartService>.PassSkippedStandby(_logger, nameof(PipelineStoredRunStartService));
            return;
        }

        _liveSince ??= _time.GetTimestamp();
        try
        {
            await _starter.Start(_time.GetElapsedTime(_liveSince.Value), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // An exception here would stop the host.
            PipelineRunRecoveryLog<PipelineStoredRunStartService>.StoredRunsNotRead(_logger, ex.Message);
        }
    }
}
