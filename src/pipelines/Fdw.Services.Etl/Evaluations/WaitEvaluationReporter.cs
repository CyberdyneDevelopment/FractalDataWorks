using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Execution;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// Tells the evaluations of the run queue (FDW-9495, <see cref="IEvaluations{TSubject}"/> of <see cref="RunQueue"/>) how many runs are waiting to start (FDW-3975), for each
/// pipeline and each schedule that has runs waiting and for the server, so the Waits evaluations attached to them judge their rules and fire their consequence (an alert on an
/// escalation policy, or notification rules).
/// </summary>
/// <remarks>
/// <para>
/// Why a subject that has just run out of waiting runs is reported once with 0: a rule that fires on entry fires when its criteria start to hold and holds its fire until they stop,
/// and the evaluations can only see that they stopped if they are told the count that stopped them.
/// </para>
/// <para>
/// The server has no domain row: the evaluations of the server belong to a tenant, and the subject is the server in that tenant, judged with every run that waits on the server
/// (the waiting runs of all tenants, whether or not they name one) for each tenant that has a run waiting. A tenant whose own runs have drained is reported once more with the
/// count the server still has, not with 0, since the server's runs have not. The servers reported are kept apart from the pipelines and schedules reported, so a drained subject's
/// count is chosen by which of the two it was kept in, never by its kind.
/// </para>
/// <para>
/// A waiting run that names no tenant is not counted for a pipeline or schedule and is logged: a subject needs the tenant its alert would open under, and none is assumed. A run that names a schedule that
/// carries no schedule Id is counted for its pipeline only, and is logged. This is called from the one loop of <see cref="WaitEvaluationMonitor"/>, so it keeps the
/// subjects it last reported without a lock.
/// </para>
/// <para>
/// Why it opens a scope for each subject (FDW-4611): this is a singleton and the evaluations are scoped (their policies hand the scope's services to the consequence handlers), so a
/// singleton that took them would keep one set of handlers for every tenant for the life of the process. Each subject is reported in a scope that works under the tenant the
/// subject belongs to; the monitor's loop has no request flow of its own to take a tenant from.
/// </para>
/// </remarks>
public sealed class WaitEvaluationReporter
{
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly ILogger<WaitEvaluationReporter> _logger;
    private Dictionary<WaitSubject, Guid> _reportedQueues = [];
    private HashSet<Guid> _reportedServers = [];

    // What a count is of: a pipeline or a schedule, by name, in a tenant.
    private readonly record struct WaitSubject(IEvaluationSubjectKind Kind, string Name, Guid TenantId);

    /// <summary>Initializes a new instance of the <see cref="WaitEvaluationReporter"/> class.</summary>
    /// <param name="scopes">Opens the scope each report resolves the evaluations that judge the subject in.</param>
    /// <param name="time">The clock the moment a subject is judged at is read from (FDW-9493).</param>
    /// <param name="logger">The logger.</param>
    public WaitEvaluationReporter(IServiceScopeFactory scopes, TimeProvider time, ILogger<WaitEvaluationReporter>? logger = null)
    {
        _scopes = scopes;
        _time = time;
        _logger = logger ?? NullLogger<WaitEvaluationReporter>.Instance;
    }

    /// <summary>Reports the waiting runs of each pipeline and schedule in a snapshot of the queue, and of the server in each tenant that has a run waiting.</summary>
    /// <param name="snapshot">The queue as it stood after a change.</param>
    /// <param name="cancellationToken">Cancels the report.</param>
    /// <returns>A task that ends when every subject has been reported.</returns>
    public async Task Report(PipelineRunQueueSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        var waiting = new Dictionary<WaitSubject, (Guid SubjectId, long Count)>();
        CountPipelines(snapshot, waiting);
        CountSchedules(snapshot, waiting);
        foreach (var queue in waiting)
        {
            await Send(new RunQueue(queue.Key.Kind, queue.Value.SubjectId, queue.Key.Name, queue.Key.TenantId, _time.GetUtcNow(), queue.Value.Count), cancellationToken)
                .ConfigureAwait(false);
        }

        foreach (var drained in _reportedQueues.Where(pair => !waiting.ContainsKey(pair.Key)).ToList())
        {
            await Send(new RunQueue(drained.Key.Kind, drained.Value, drained.Key.Name, drained.Key.TenantId, _time.GetUtcNow(), 0), cancellationToken).ConfigureAwait(false);
        }

        var servers = snapshot.Waiting.Select(entry => entry.Run.TenantId).OfType<Guid>().ToHashSet();
        foreach (var tenantId in servers.Union(_reportedServers).ToList())
        {
            await Send(Server(tenantId, snapshot.Waiting.Count), cancellationToken).ConfigureAwait(false);
        }

        _reportedQueues = waiting.ToDictionary(pair => pair.Key, pair => pair.Value.SubjectId);
        _reportedServers = servers;
    }

    private RunQueue Server(Guid tenantId, long waitingRuns)
    {
        var server = EvaluationSubjectKinds.ByName("Server");
        return new RunQueue(server, tenantId, server.Name, tenantId, _time.GetUtcNow(), waitingRuns);
    }

    private void CountPipelines(PipelineRunQueueSnapshot snapshot, Dictionary<WaitSubject, (Guid SubjectId, long Count)> counted)
    {
        foreach (var run in snapshot.Waiting.Select(entry => entry.Run))
        {
            if (run.TenantId is not { } tenantId)
            {
                WaitEvaluationLog<WaitEvaluationReporter>.WaitingRunHasNoTenant(_logger, run.PipelineName);
                continue;
            }

            Add(counted, new WaitSubject(EvaluationSubjectKinds.ByName("Pipeline"), run.PipelineName, tenantId), run.PipelineId);
        }
    }

    private void CountSchedules(PipelineRunQueueSnapshot snapshot, Dictionary<WaitSubject, (Guid SubjectId, long Count)> counted)
    {
        foreach (var run in snapshot.Waiting.Select(entry => entry.Run))
        {
            if (run.TenantId is not { } tenantId || run.ScheduleName is not { } schedule)
            {
                continue;
            }

            if (run.ScheduleId is not { } scheduleId)
            {
                WaitEvaluationLog<WaitEvaluationReporter>.WaitingRunHasNoScheduleId(_logger, run.PipelineName, schedule);
                continue;
            }

            Add(counted, new WaitSubject(EvaluationSubjectKinds.ByName("Schedule"), schedule, tenantId), scheduleId);
        }
    }

    private static void Add(Dictionary<WaitSubject, (Guid SubjectId, long Count)> counted, WaitSubject subject, Guid subjectId) =>
        counted[subject] = counted.TryGetValue(subject, out var seen) ? (seen.SubjectId, seen.Count + 1) : (subjectId, 1);

    private async Task Send(RunQueue subject, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopes.CreateScope();
            using var tenant = new SystemAuthenticationContextScope(scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>(), subject.TenantId);
            var report = await scope.ServiceProvider.GetRequiredService<IEvaluations<RunQueue>>().Judge(subject, cancellationToken).ConfigureAwait(false);
            if (report.IsFailure)
            {
                // A report has no caller, and one subject that is not judged must not stop the others.
                report.LogAndEnd(reason => WaitEvaluationLog<WaitEvaluationReporter>.WaitingRunsNotJudged(_logger, subject.Name, reason.Message));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            WaitEvaluationLog<WaitEvaluationReporter>.WaitingRunsReportFailed(_logger, ex, subject.Name);
        }
    }
}
