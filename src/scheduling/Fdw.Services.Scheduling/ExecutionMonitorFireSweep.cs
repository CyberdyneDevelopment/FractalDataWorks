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
    private readonly ILogger<ExecutionMonitorFireSweep> _logger;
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> Evaluate(CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var read = await scope.ServiceProvider.GetRequiredService<IExecutionMonitorSubjects>().Of(EvaluationSubjectKinds.ByName("Schedule"), cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is null)
        {
            ExecutionMonitorFireSweepLog<ExecutionMonitorFireSweep>.WatchedNotRead(_logger, read.CurrentMessage);
            return read.PassUp();
        }

        var watched = readValue;
        var accessor = scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>();
        var judged = 0;
        foreach (var subject in watched)
        {
            judged += await Judge(scope.ServiceProvider, accessor, subject, cancellationToken).ConfigureAwait(false) ? 1 : 0;
        }

        _judged = judged;
        ExecutionMonitorFireSweepLog<ExecutionMonitorFireSweep>.PassJudged(_logger, judged, watched.Count);
        return Result.Succeeded();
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
            if (!schedule.HasSucceeded(out var scheduleValue))
            {
                // A sweep has no caller, and one schedule that fails must not stop the others.
                schedule.LogAndEnd(reason => ExecutionMonitorFireSweepLog<ExecutionMonitorFireSweep>.ScheduleNotRead(_logger, subject.SubjectId, reason.Message));
                return false;
            }

            if (scheduleValue is not { } found)
            {
                ExecutionMonitorFireSweepLog<ExecutionMonitorFireSweep>.ScheduleGone(_logger, subject.SubjectId);
                return false;
            }

            var watch = await Watch(services.GetRequiredService<IExecutionTracker>(), subject, found, cancellationToken).ConfigureAwait(false);
            if (!watch.HasSucceeded(out var watchValue) || watchValue is not { } measured)
            {
                // A sweep has no caller, and one schedule that fails must not stop the others.
                watch.LogAndEnd(reason => ExecutionMonitorFireSweepLog<ExecutionMonitorFireSweep>.ScheduleNotRead(_logger, subject.SubjectId, reason.Message));
                return false;
            }

            var report = await services.GetRequiredService<IEvaluations<ScheduleWatch>>().Judge(measured, cancellationToken).ConfigureAwait(false);
            if (!report.IsSuccess)
            {
                // A sweep has no caller, and one schedule that fails must not stop the others.
                report.LogAndEnd(reason => ExecutionMonitorFireSweepLog<ExecutionMonitorFireSweep>.ScheduleNotJudged(_logger, found.Name, reason.Message));
                return false;
            }

            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ExecutionMonitorFireSweepLog<ExecutionMonitorFireSweep>.ScheduleJudgmentFailed(_logger, ex, subject.SubjectId);
            return false;
        }
    }

    // The schedule as the sweep sees it now: its next due time, its newest fire, and whether the due time has passed with no fire seen for it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ScheduleWatch>> Watch(
        IExecutionTracker executions, WatchedSubject subject, IScheduleImplementationConfiguration schedule, CancellationToken cancellationToken)
    {
        var fire = ExecutionItemTypes.ByName("ScheduleFire");
        var running = await executions.Running(fire, subject.SubjectId, cancellationToken).ConfigureAwait(false);
        if (!running.HasSucceeded(out var runningValue) || runningValue is null)
        {
            return running.PassUp<ScheduleWatch>();
        }

        var last = await executions.Last(fire, subject.SubjectId, cancellationToken).ConfigureAwait(false);
        if (!last.HasSucceeded(out var lastValue))
        {
            return last.PassUp<ScheduleWatch>();
        }

        var at = _time.GetUtcNow();
        IReadOnlyList<IExecutionItem> seen = [.. runningValue.Concat(lastValue?.Found ?? [])];
        var missed = schedule.NextRunTime is { } due && due < at && !seen.Any(item => item.DueAt is { } dueAt && dueAt >= due);
        return Result<ScheduleWatch>.Succeeded(new ScheduleWatch(
            subject.SubjectId,
            schedule.Name,
            subject.TenantId,
            at,
            schedule.NextRunTime,
            (lastValue?.Found ?? []).Select(item => (DateTimeOffset?)item.CreatedAt).FirstOrDefault(),
            missed ? 1 : 0));
    }
}
