using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Reads the pipeline run limits again on an ETL host, for every tenant whose runs wait, are held or are in flight, and puts them in force (FDW-9639).
/// </summary>
/// <remarks>
/// A run reads the limits when it is admitted. Before, a waiting run kept the limits it was admitted under, so a raised limit reached it only after a restart. Each
/// pass of this refresh reads MaxConcurrentPipelineRunsPerServer and MaxConcurrentPipelineRunsPerTenant through the settings provider, as the system, and hands what it
/// read to the scheduler, which starts the runs a raised limit allows on that pass and starts none beyond a lowered one. The reads are answered from the settings
/// rows the configuration gateway caches, which a write of a setting drops in every process (FDW-4782), so a pass costs no store read while nothing changed. A pass
/// with nothing waiting or running reads nothing. How often it passes is the pipeline type's declared RunLimitRefreshSeconds.
/// </remarks>
public sealed class PipelineRunLimitRefresh : BackgroundService
{
    private readonly PipelineRunScheduler _scheduler;
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeSpan _interval;
    private readonly TimeProvider _time;
    private readonly ILogger<PipelineRunLimitRefresh> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunLimitRefresh"/> class.</summary>
    /// <param name="scheduler">The scheduler the limits are put in force in.</param>
    /// <param name="scopes">Makes the scope each pass reads the settings in.</param>
    /// <param name="interval">How often a pass reads the limits: the pipeline type's RunLimitRefreshSeconds.</param>
    /// <param name="time">The clock the passes are timed by.</param>
    /// <param name="logger">The logger.</param>
    public PipelineRunLimitRefresh(PipelineRunScheduler scheduler, IServiceScopeFactory scopes, TimeSpan interval, TimeProvider time, ILogger<PipelineRunLimitRefresh>? logger = null)
    {
        _scheduler = scheduler;
        _scopes = scopes;
        _interval = interval;
        _time = time;
        _logger = logger ?? NullLogger<PipelineRunLimitRefresh>.Instance;
    }

    /// <summary>Reads the limits once for every tenant whose runs wait, are held or are in flight, and puts them in force.</summary>
    /// <param name="cancellationToken">Ends the reads.</param>
    /// <returns>A task that completes when the pass has read every tenant's limits; a tenant whose limits could not be read keeps the limits in force, and says so.</returns>
    public async Task Refresh(CancellationToken cancellationToken = default)
    {
        var tenants = _scheduler.Tenants();
        if (tenants.Count == 0)
        {
            return;
        }

        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>().Current = new SystemAuthenticationContext();
            var settings = scope.ServiceProvider.GetRequiredService<IEffectiveSettingsProvider>();
            foreach (var tenant in tenants)
            {
                var read = await PipelineRunLimits.Read(settings, tenant, _logger, cancellationToken).ConfigureAwait(false);
                if (read.IsCancelled)
                {
                    return;
                }

                if (!read.HasSucceeded(out var limits) || limits is null)
                {
                    // A pass has no caller; the limits read before stay in force. The read has logged its reason.
                    read.PassUp().LogAndEnd(_ => PipelineRunSchedulerLog<PipelineRunLimitRefresh>.LimitsUnread(_logger));
                    continue;
                }

                _scheduler.LimitsRead(tenant, limits);
            }
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval, _time);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            await Refresh(stoppingToken).ConfigureAwait(false);
        }
    }
}
