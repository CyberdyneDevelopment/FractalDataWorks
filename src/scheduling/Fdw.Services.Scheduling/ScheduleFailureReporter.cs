using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Scheduling;

/// <summary>
/// Judges a fire of a schedule (FDW-6144, FDW-9494) as a <see cref="ScheduleFireAttempt"/> against the evaluations attached to the schedule and those attached to the tenant's
/// Server, through <see cref="IEvaluations{TSubject}"/>.
/// </summary>
/// <remarks>
/// Why the schedule is the subject even for an evaluation attached to the tenant: a rule that fires on entry is entered per subject, and the firing of a rule carries its
/// subject. Judged as the tenant, one schedule's success would end another's entry and a firing would not say which schedule failed. Judged as the schedule, each schedule has
/// its own entry and the firing carries that schedule, which is what <c>PauseSchedule</c> pauses.
/// </remarks>
public sealed class ScheduleFailureReporter : IScheduleFailureReporter
{
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly ILogger<ScheduleFailureReporter> _logger;

    /// <summary>Initializes a new instance of the <see cref="ScheduleFailureReporter"/> class.</summary>
    /// <param name="scopes">Gives the scope the evaluations are read and judged in, under the schedule's tenant.</param>
    /// <param name="time">The clock the moment a subject is judged at is read from (FDW-9493).</param>
    /// <param name="logger">The logger.</param>
    public ScheduleFailureReporter(IServiceScopeFactory scopes, TimeProvider time, ILogger<ScheduleFailureReporter>? logger = null)
    {
        _scopes = scopes;
        _time = time;
        _logger = logger ?? NullLogger<ScheduleFailureReporter>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Report(ScheduleFireReport fire, CancellationToken cancellationToken = default)
    {
        if (fire.TenantId is not { } tenant)
        {
            return Failure.From(ScheduleFailureLog<ScheduleFailureReporter>.TenantMissing(_logger, fire.ScheduleId, fire.ScheduleName));
        }

        using var scope = _scopes.CreateScope();
        using var asTenant = new SystemAuthenticationContextScope(scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>(), tenant);
        var evaluations = scope.ServiceProvider.GetRequiredService<IEvaluations<ScheduleFireAttempt>>();
        var subject = new ScheduleFireAttempt(
            EvaluationSubjectKinds.ByName("Schedule"), fire.ScheduleId, fire.ScheduleName, tenant, _time.GetUtcNow(), fire.ScheduledAt, fire.TriggeredAt, fire.Started,
            fire.ConsecutiveFailures);
        var own = await evaluations.Attached(subject, subject.Kind, fire.ScheduleId, cancellationToken).ConfigureAwait(false);
        if (own.IsCancelled)
        {
            return own.WithoutValue();
        }

        if (!own.HasSucceeded(out var ownValue) || ownValue is not { } ownEvaluations)
        {
            return Failure.Combine([Failure.From(ScheduleFailureLog<ScheduleFailureReporter>.EvaluationsNotRead(_logger, fire.ScheduleId, own.CurrentMessage)), own.PassUp()]);
        }

        var wide = await evaluations.Attached(subject, EvaluationSubjectKinds.ByName("Server"), tenant, cancellationToken).ConfigureAwait(false);
        if (wide.IsCancelled)
        {
            return wide.WithoutValue();
        }

        if (!wide.HasSucceeded(out var wideValue) || wideValue is not { } wideEvaluations)
        {
            return Failure.Combine([Failure.From(ScheduleFailureLog<ScheduleFailureReporter>.EvaluationsNotRead(_logger, fire.ScheduleId, wide.CurrentMessage)), wide.PassUp()]);
        }

        var report = await evaluations.Judge(subject, [.. ownEvaluations, .. wideEvaluations], cancellationToken).ConfigureAwait(false);
        if (report.IsCancelled)
        {
            return report.WithoutValue();
        }

        if (!report.HasSucceeded(out var reportValue) || reportValue is not { } judgement)
        {
            return Failure.Combine([Failure.From(ScheduleFailureLog<ScheduleFailureReporter>.NotJudged(_logger, fire.ScheduleId, report.CurrentMessage)), report.PassUp()]);
        }

        ScheduleFailureLog<ScheduleFailureReporter>.Reported(_logger, fire.ScheduleId, fire.ScheduleName, fire.ConsecutiveFailures, judgement.EvaluationsJudged, judgement.Fired.Count);
        return Result.Succeeded();
    }
}
