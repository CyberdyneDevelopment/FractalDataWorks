using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Scheduling;

/// <summary>
/// Judges the schedules ExecutionMonitor evaluations watch, every <see cref="ExecutionMonitorSettings.SweepSeconds"/> (FDW-9502). A fire that does not happen raises no event,
/// so this sweep reports each watched schedule as a <see cref="ScheduleWatch"/>: the next due time the scheduling engine wrote on the schedule's row, and the newest fire read
/// through the executions contract. Each pass runs only on the live slot and in the system context (<see cref="SchedulerBackgroundServiceBase"/>), and each schedule is read
/// and judged under the tenant of its link.
/// </summary>
/// <remarks>
/// Why the row's NextRunTime and not a trigger's own arithmetic: the engine that fires a schedule writes its next fire time on each fire, so it is the one due time that holds
/// whatever the trigger kind. A schedule the engine has stated no next fire for has no due time, and the sweep reports none rather than make one up.
/// </remarks>
public sealed class ExecutionMonitorFireSweep : SchedulerBackgroundServiceBase
{
    private readonly ExecutionMonitorSettings _settings;
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private int _judged;

    /// <summary>Initializes a new instance of the <see cref="ExecutionMonitorFireSweep"/> class.</summary>
    /// <param name="authContextAccessor">The accessor each pass is elevated on.</param>
    /// <param name="role">Says whether this copy of the host is the live one.</param>
    /// <param name="settings">How often the sweep passes.</param>
    /// <param name="scopes">Opens the scope each pass reads and judges in.</param>
    /// <param name="time">The clock the subjects are measured at.</param>
    /// <param name="logger">The logger.</param>
    public ExecutionMonitorFireSweep(
        IAuthenticationContextAccessor authContextAccessor, ISlotRole role, ExecutionMonitorSettings settings, IServiceScopeFactory scopes, TimeProvider time,
        ILogger<ExecutionMonitorFireSweep>? logger = null)
        : base(authContextAccessor, role, logger)
    {
        _settings = settings;
        _scopes = scopes;
        _time = time;
        _logger = logger ?? NullLogger<ExecutionMonitorFireSweep>.Instance;
    }

    /// <inheritdoc/>
    protected override TimeSpan EvaluationInterval => TimeSpan.FromSeconds(_settings.SweepSeconds);

    /// <inheritdoc/>
    protected override int LastEvaluatedCount => _judged;

    /// <inheritdoc/>
    protected override async Task<IGenericResult> Evaluate(CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var read = await scope.ServiceProvider.GetRequiredService<IExecutionMonitorSubjects>().Of(EvaluationSubjectKinds.ByName("Schedule"), cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            ExecutionMonitorFireSweepLog.WatchedNotRead(_logger, read.CurrentMessage);
            return read;
        }

        var watched = read.Value ?? [];
        var accessor = scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>();
        var judged = 0;
        foreach (var subject in watched)
        {
            judged += await Judge(scope.ServiceProvider, accessor, subject, cancellationToken).ConfigureAwait(false) ? 1 : 0;
        }

        _judged = judged;
        ExecutionMonitorFireSweepLog.PassJudged(_logger, judged, watched.Count);
        return GenericResult.Success();
    }

    // Reads one schedule and its fires under the tenant of its link, then judges it; true when it was judged. A failure is logged and the sweep goes on.
    private async Task<bool> Judge(IServiceProvider services, IAuthenticationContextAccessor accessor, WatchedSubject subject, CancellationToken cancellationToken)
    {
        try
        {
            using var tenant = new SystemAuthenticationContextScope(accessor, subject.TenantId);
            // The schedule's record only (FDW-10803): the sweep judges its fires, never a member another domain fills, so the read needs no
            // DescriptionLanguage. The level and the tenant it reads under are unchanged.
            var schedule = await services.GetRequiredService<IScheduleConfigurationProvider>()
                .Get(subject.SubjectId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (schedule.IsFailure)
            {
                ExecutionMonitorFireSweepLog.ScheduleNotRead(_logger, subject.SubjectId, schedule.CurrentMessage);
                return false;
            }

            if (schedule.Value is not { } found)
            {
                ExecutionMonitorFireSweepLog.ScheduleGone(_logger, subject.SubjectId);
                return false;
            }

            var watch = await Watch(services.GetRequiredService<IExecutionTracker>(), subject, found, cancellationToken).ConfigureAwait(false);
            if (watch.IsFailure || watch.Value is not { } measured)
            {
                ExecutionMonitorFireSweepLog.ScheduleNotRead(_logger, subject.SubjectId, watch.CurrentMessage);
                return false;
            }

            var report = await services.GetRequiredService<IEvaluations<ScheduleWatch>>().Judge(measured, cancellationToken).ConfigureAwait(false);
            if (report.IsFailure)
            {
                ExecutionMonitorFireSweepLog.ScheduleNotJudged(_logger, found.Name, report.CurrentMessage);
                return false;
            }

            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ExecutionMonitorFireSweepLog.ScheduleJudgmentFailed(_logger, ex, subject.SubjectId);
            return false;
        }
    }

    // The schedule as the sweep sees it now: its next due time, its newest fire, and whether the due time has passed with no fire seen for it.
    private async Task<IGenericResult<ScheduleWatch>> Watch(
        IExecutionTracker executions, WatchedSubject subject, IScheduleImplementationConfiguration schedule, CancellationToken cancellationToken)
    {
        var fire = ExecutionItemTypes.ByName("ScheduleFire");
        var running = await executions.Running(fire, subject.SubjectId, cancellationToken).ConfigureAwait(false);
        if (running.IsFailure)
        {
            return running.ToNewResult<ScheduleWatch>();
        }

        var last = await executions.Last(fire, subject.SubjectId, cancellationToken).ConfigureAwait(false);
        if (last.IsFailure)
        {
            return last.ToNewResult<ScheduleWatch>();
        }

        var at = _time.GetUtcNow();
        IReadOnlyList<IExecutionItem> seen = [.. (running.Value ?? []).Concat(last.Value?.Found ?? [])];
        var missed = schedule.NextRunTime is { } due && due < at && !seen.Any(item => item.DueAt is { } dueAt && dueAt >= due);
        return GenericResult<ScheduleWatch>.Success(new ScheduleWatch(
            subject.SubjectId,
            schedule.Name,
            subject.TenantId,
            at,
            schedule.NextRunTime,
            (last.Value?.Found ?? []).Select(item => (DateTimeOffset?)item.CreatedAt).FirstOrDefault(),
            missed ? 1 : 0));
    }
}
