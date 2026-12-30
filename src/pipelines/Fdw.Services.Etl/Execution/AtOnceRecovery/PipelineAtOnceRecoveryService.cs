using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution.AtOnceRecovery;

/// <summary>
/// The sweep that finds the runs carried out at once whose claim lapsed (FDW-6986): at the host's start, and then every <c>PipelineRunClaimRenewalSeconds</c>, it asks the claim procedure for the lapsed
/// rows (a renewal of no run, which renews nothing and answers every row whose lease has passed) and has <see cref="PipelineAtOnceRecovery"/> judge them with the ones other calls answered.
/// A host that does not run pipelines does not register it.
/// </summary>
internal sealed class PipelineAtOnceRecoveryService : BackgroundService
{
    private readonly PipelineAtOnceRecovery _recovery;
    private readonly IServiceScopeFactory _scopes;
    private readonly PipelineRunClaimSettingsHolder _settings;
    private readonly ISlotRole _role;
    private readonly ILogger<PipelineAtOnceRecoveryService> _logger;
    private Task<Result>? _firstSweep;

    /// <summary>Initializes a new instance of the <see cref="PipelineAtOnceRecoveryService"/> class.</summary>
    /// <param name="recovery">Judges the lapsed claims.</param>
    /// <param name="scopes">Gives each sweep a scope of its own, since the claim service is scoped.</param>
    /// <param name="settings">Holds the four numbers of the claim, read when the host starts: the renewal interval is the sweep's (FDW-9102).</param>
    /// <param name="role">The role of this copy of an A/B slot app, asked before every sweep: a standby copy sweeps and settles nothing (FDW-8432).</param>
    /// <param name="logger">The logger.</param>
    public PipelineAtOnceRecoveryService(
        PipelineAtOnceRecovery recovery, IServiceScopeFactory scopes, PipelineRunClaimSettingsHolder settings, ISlotRole role, ILogger<PipelineAtOnceRecoveryService>? logger = null)
    {
        _recovery = recovery;
        _scopes = scopes;
        _settings = settings;
        _role = role;
        _logger = logger ?? NullLogger<PipelineAtOnceRecoveryService>.Instance;
    }

    /// <summary>Makes the first sweep for lapsed claims, which needs the operational store, before the host listens (FDW-8827): a host that cannot make it does not start.</summary>
    /// <param name="cancellationToken">The host's start token.</param>
    /// <returns>A task that ends when the first sweep is made and the loop is started.</returns>
    /// <exception cref="PipelineStartRefusedException">The first sweep failed; its message was logged where it was made.</exception>
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        PipelineRunRecoveryLog<PipelineAtOnceRecoveryService>.StartWorkAsked(_logger, nameof(PipelineAtOnceRecoveryService));
        var swept = await FirstSweep(cancellationToken).ConfigureAwait(false);
        if (!swept.IsSuccess)
        {
            throw new PipelineStartRefusedException(nameof(PipelineAtOnceRecoveryService), swept);
        }

        await base.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // The first sweep is the host's start work (FDW-8827): StartAsync makes it before the host listens, and this loop uses that result and does not
            // sweep twice; a sweep that fails from here on is named and asked for again at the next interval.
            _ = await FirstSweep(stoppingToken).ConfigureAwait(false);
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(_settings.Settings.RenewalSeconds), stoppingToken).ConfigureAwait(false);
                _ = await SweepAndSettle(false, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping: the lapsed claims not yet judged are asked for again by the next host's first sweep, or were answered to a caller that gave them here.
        }
    }

    // The first sweep is made once, by whichever of StartAsync (before the host listens) and this service's loop asks first, and the other uses its result (FDW-8827, FDW-9078).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result> FirstSweep(CancellationToken cancellationToken) => _firstSweep ??= SweepAndSettle(true, cancellationToken);

    // A sweep that failed: at the host's start it is the host's refusal to start, and later it is asked for again at the next interval.
    [ReturnsResultCodes(60885, 60890)]
    private IGenericMessage Failed(bool atStart, string? reason) => atStart ? PipelineAtOnceRecoveryLog<PipelineAtOnceRecoveryService>.FirstSweepFailed(_logger, reason) : PipelineAtOnceRecoveryLog<PipelineAtOnceRecoveryService>.SweepFailed(_logger, reason);

    // Why nothing that goes wrong ends the loop (FDW-6986): a sweep that failed is named and asked for again at the next interval, and a host's background service that throws would stop the host.
    // The failure is given to the caller as well, which only the host's start acts on (FDW-8827).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> SweepAndSettle(bool atStart, CancellationToken cancellationToken)
    {
        try
        {
            // Why both are gated (FDW-8432): the sweep deletes every lapsed claim row in the store, and every claim call answers every lapsed
            // row of any copy, so settling would close runs another copy claimed. A standby copy does neither; the claims its own calls were
            // answered wait in memory and are settled once it is live (a copy that restarts first forgets them: the recovery's known limit).
            if (!MaySweep())
            {
                return Result.Succeeded();
            }

            var swept = await Sweep(atStart, cancellationToken).ConfigureAwait(false);
            await _recovery.Settle(cancellationToken).ConfigureAwait(false);
            return swept;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure.From(Failed(atStart, ex.Message));
        }
    }

    // Read before every sweep, not once at start: a swap changes a running copy's role. A role that cannot be read is not live, and the gate
    // has said why. A host with no slot file is not gated.
    private bool MaySweep()
    {
        var mayRun = _role.BackgroundWorkMayRun();
        if (!mayRun.HasSucceeded(out var mayRunValue))
        {
            // A pass has no caller; the slot role has logged why it could not be read.
            mayRun.LogAndEnd(_ => SlotRoleLog<PipelineAtOnceRecoveryService>.PassSkippedRoleUnknown(_logger, nameof(PipelineAtOnceRecoveryService)));
            return false;
        }

        if (mayRunValue is not true)
        {
            SlotRoleLog<PipelineAtOnceRecoveryService>.PassSkippedStandby(_logger, nameof(PipelineAtOnceRecoveryService));
            return false;
        }

        return true;
    }

    // A renewal of no run: it renews nothing, deletes the rows whose lease has passed and answers them, and the claim service gives them to the recovery.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Sweep(bool atStart, CancellationToken cancellationToken)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            // The sweep has no caller: a declared operational store refuses one that is not the system (FDW-10434).
            using var system = new SystemAuthenticationContextScope(scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>());
            var swept = await scope.ServiceProvider.GetRequiredService<IPipelineRunClaimService>().Renew(
                [], scope.ServiceProvider.GetRequiredService<IHostEnvironment>().ApplicationName, scope.ServiceProvider.GetRequiredService<ISlotRole>().SlotName, cancellationToken).ConfigureAwait(false);
            if (swept.IsCancelled)
            {
                return swept.WithoutValue();
            }

            if (swept.IsFailure)
            {
                return Failure.Combine([Failure.From(Failed(atStart, swept.CurrentMessage)), swept.PassUp()]);
            }

            return Result.Succeeded();
        }
    }
}
