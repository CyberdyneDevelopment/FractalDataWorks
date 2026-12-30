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
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Slots;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// Judges the pipelines ExecutionMonitor evaluations watch, every <see cref="ExecutionMonitorSettings.SweepSeconds"/> (FDW-9502). A run that never starts, or never ends, raises
/// no event, so this sweep reports each watched pipeline as a <see cref="PipelineWatch"/>: its runs that have not ended, read through the executions contract, and when its
/// newest run was created. It runs only on the live slot (<see cref="RoleGatedBackgroundService"/>); the entries of ops.EvaluationEntry keep an occurrence from firing twice
/// across passes and across a swap.
/// </summary>
public sealed class ExecutionMonitorRunSweep : RoleGatedBackgroundService
{
    private readonly ExecutionMonitorSettings _settings;
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly ILogger<ExecutionMonitorRunSweep> _logger;

    /// <summary>Initializes a new instance of the <see cref="ExecutionMonitorRunSweep"/> class.</summary>
    /// <param name="role">Says whether this copy of the host is the live one.</param>
    /// <param name="settings">How often the sweep passes.</param>
    /// <param name="scopes">Opens the scope each pass reads and judges in.</param>
    /// <param name="time">The clock the subjects are measured at.</param>
    /// <param name="logger">The logger.</param>
    public ExecutionMonitorRunSweep(ISlotRole role, ExecutionMonitorSettings settings, IServiceScopeFactory scopes, TimeProvider time, ILogger<ExecutionMonitorRunSweep>? logger = null)
        : base(role, logger)
    {
        _settings = settings;
        _scopes = scopes;
        _time = time;
        _logger = logger ?? NullLogger<ExecutionMonitorRunSweep>.Instance;
    }

    /// <inheritdoc/>
    protected override TimeSpan Interval => TimeSpan.FromSeconds(_settings.SweepSeconds);

    /// <inheritdoc/>
    protected override async Task Pass(CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>();
        IReadOnlyList<WatchedSubject> watched;
        using (new SystemAuthenticationContextScope(accessor))
        {
            var read = await scope.ServiceProvider.GetRequiredService<IExecutionMonitorSubjects>().Of(EvaluationSubjectKinds.ByName("Pipeline"), cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue) || readValue is null)
            {
                // A sweep has no caller; the next pass reads the links again.
                read.PassUp().LogAndEnd(reason => ExecutionMonitorRunSweepLog<ExecutionMonitorRunSweep>.WatchedNotRead(_logger, reason.Message));
                return;
            }

            watched = readValue;
        }

        var judged = 0;
        foreach (var subject in watched)
        {
            judged += await Judge(scope.ServiceProvider, accessor, subject, cancellationToken).ConfigureAwait(false) ? 1 : 0;
        }

        ExecutionMonitorRunSweepLog<ExecutionMonitorRunSweep>.PassJudged(_logger, judged, watched.Count);
    }

    // Reads one pipeline and its runs under the tenant of its link, then judges it; true when it was judged. A failure is logged and the sweep goes on.
    private async Task<bool> Judge(IServiceProvider services, IAuthenticationContextAccessor accessor, WatchedSubject subject, CancellationToken cancellationToken)
    {
        try
        {
            using var tenant = new SystemAuthenticationContextScope(accessor, subject.TenantId);
            var pipeline = await services.GetRequiredService<IPipelineConfigurationProvider>().Get(subject.SubjectId, cancellationToken).ConfigureAwait(false);
            if (!pipeline.HasSucceeded(out var pipelineValue))
            {
                // A sweep has no caller, and one pipeline that fails must not stop the others.
                pipeline.LogAndEnd(reason => ExecutionMonitorRunSweepLog<ExecutionMonitorRunSweep>.PipelineNotRead(_logger, subject.SubjectId, reason.Message));
                return false;
            }

            if (pipelineValue is not { } found)
            {
                ExecutionMonitorRunSweepLog<ExecutionMonitorRunSweep>.PipelineGone(_logger, subject.SubjectId);
                return false;
            }

            var watch = await Watch(services.GetRequiredService<IExecutionTracker>(), subject, found.Name, cancellationToken).ConfigureAwait(false);
            if (!watch.HasSucceeded(out var watchValue) || watchValue is not { } measured)
            {
                // A sweep has no caller, and one pipeline that fails must not stop the others.
                watch.PassUp().LogAndEnd(reason => ExecutionMonitorRunSweepLog<ExecutionMonitorRunSweep>.PipelineNotRead(_logger, subject.SubjectId, reason.Message));
                return false;
            }

            var report = await services.GetRequiredService<IEvaluations<PipelineWatch>>().Judge(measured, cancellationToken).ConfigureAwait(false);
            if (!report.IsSuccess)
            {
                // A sweep has no caller, and one pipeline that fails must not stop the others.
                report.LogAndEnd(reason => ExecutionMonitorRunSweepLog<ExecutionMonitorRunSweep>.PipelineNotJudged(_logger, found.Name, reason.Message));
                return false;
            }

            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ExecutionMonitorRunSweepLog<ExecutionMonitorRunSweep>.PipelineJudgmentFailed(_logger, ex, subject.SubjectId);
            return false;
        }
    }

    // The pipeline as the sweep sees it now: its runs that have started and not ended, those still waiting to start, and when its newest run was created.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<PipelineWatch>> Watch(IExecutionTracker executions, WatchedSubject subject, string name, CancellationToken cancellationToken)
    {
        var job = ExecutionItemTypes.ByName("Job");
        var running = await executions.Running(job, subject.SubjectId, cancellationToken).ConfigureAwait(false);
        if (!running.HasSucceeded(out var runningValue) || runningValue is null)
        {
            return running.PassUp<PipelineWatch>();
        }

        var last = await executions.Last(job, subject.SubjectId, cancellationToken).ConfigureAwait(false);
        if (!last.HasSucceeded(out var lastValue))
        {
            return last.PassUp<PipelineWatch>();
        }

        var at = _time.GetUtcNow();
        var items = runningValue;
        var started = items.SelectMany(item => item.StartedAt is { } start ? [at - start] : Array.Empty<TimeSpan>()).ToList();
        var waiting = items.Where(item => item.StartedAt is null).Select(item => at - item.CreatedAt).ToList();
        return Result<PipelineWatch>.Succeeded(new PipelineWatch(
            subject.SubjectId,
            name,
            subject.TenantId,
            at,
            (lastValue?.Found ?? []).Select(item => (DateTimeOffset?)item.CreatedAt).FirstOrDefault(),
            started.Count,
            started.Count > 0 ? started.Max() : TimeSpan.Zero,
            waiting.Count,
            waiting.Count > 0 ? waiting.Max() : TimeSpan.Zero));
    }
}
