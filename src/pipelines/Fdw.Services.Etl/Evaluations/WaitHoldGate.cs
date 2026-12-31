using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Etl.Execution;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// Answers whether a run that arrives is taken (FDW-3975): it asks the evaluations of the run queue (FDW-9495, <see cref="IEvaluations{TSubject}"/> of <see cref="RunQueue"/>)
/// which rules of the Waits evaluations attached to the owner the levels chose hold, with the waiting runs of that owner. A rule that holds refuses the run while its criteria hold; nothing is fired, since a hold is a state and not an event.
/// </summary>
/// <remarks>
/// <para>
/// The owner is the one <see cref="WaitEvaluationResolver"/> chose: the run's schedule, its pipeline, or the server. A level whose mode applies no evaluations takes every run.
/// The kind of the owner (<see cref="WaitEvaluationOwnerKinds"/>) builds the subject: the server's is the server in the run's tenant, as the reporter's is, and counts every run
/// waiting on the server.
/// </para>
/// <para>
/// A run that names no tenant, or a schedule that is not one of the schedules read, cannot be asked about, so it is not taken and the reason is logged. Nothing is assumed.
/// </para>
/// <para>
/// Why it opens a scope for each check (FDW-4611): this is a singleton, and the evaluations and the policies are scoped (the policies hand the scope's services to the
/// consequence handlers). A singleton that took them would keep the one it was built with for the life of the process. The check runs in the flow of whoever triggered the run,
/// whose ambient tenant is that caller's; the run's evaluations are the run's tenant's, so the scope works under the run's own tenant, as the stored requests of the runs do.
/// </para>
/// </remarks>
public sealed class WaitHoldGate
{
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly ILogger<WaitHoldGate> _logger;

    /// <summary>Initializes a new instance of the <see cref="WaitHoldGate"/> class.</summary>
    /// <param name="scopes">Opens the scope each check resolves the evaluation source and the evaluator in.</param>
    /// <param name="time">The clock the moment a subject is judged at is read from (FDW-9493).</param>
    /// <param name="logger">The logger.</param>
    public WaitHoldGate(IServiceScopeFactory scopes, TimeProvider time, ILogger<WaitHoldGate>? logger = null)
    {
        _scopes = scopes;
        _time = time;
        _logger = logger ?? NullLogger<WaitHoldGate>.Instance;
    }

    /// <summary>Says whether a run that arrives is taken.</summary>
    /// <param name="request">The run that arrives.</param>
    /// <param name="owner">The level the run's levels chose.</param>
    /// <param name="snapshot">The queue as it last stood.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Open, or the evaluation and the reason that refuse the run; a failure when the run cannot be asked about.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PipelineRunStopCheck>> Check(
        PipelineExecutionRequest request, WaitEvaluationLayer owner, PipelineRunQueueSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        if (!owner.Mode.StatesEvaluations)
        {
            return Result<PipelineRunStopCheck>.Succeeded(PipelineRunStopCheck.Open);
        }

        if (request.TenantId is not { } tenantId)
        {
            return Failure.From(WaitEvaluationLog<WaitHoldGate>.HoldRunHasNoTenant(_logger, request.PipelineName));
        }

        var kind = WaitEvaluationOwnerKinds.ByName(KindOf(owner));
        if (ReferenceEquals(kind, WaitEvaluationOwnerKinds.NotFound))
        {
            return Failure.From(WaitEvaluationLog<WaitHoldGate>.HoldOwnerKindUnknown(_logger, request.PipelineName, owner.Owner));
        }

        var asked = kind.Queue(request, tenantId, [.. snapshot.Waiting.Select(entry => entry.Run)], _time.GetUtcNow(), _logger);
        if (!asked.HasSucceeded(out var askedValue) || askedValue is not { } subject)
        {
            return asked.PassUp<PipelineRunStopCheck>();
        }

        // The scope and the tenant live for the rest of the check: the evaluations are read under the run's tenant and the policies' handlers are this scope's.
        using var scope = _scopes.CreateScope();
        using var tenant = new SystemAuthenticationContextScope(scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>(), tenantId);
        // Why an answer that is not there is a failure: the evaluations answer a list, empty when nothing holds; none at all is an answer that did not say, and a run is not taken
        // on what was not said.
        var matched = (await scope.ServiceProvider.GetRequiredService<IEvaluations<RunQueue>>().Holds(subject, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(WaitEvaluationLog<WaitHoldGate>.HoldEvaluationsNotRead(_logger, request.PipelineName, subject.Kind.Name)));
        if (!matched.HasSucceeded(out var held) || held is null)
        {
            return matched.PassUp<PipelineRunStopCheck>();
        }

        // Why each matching rule's policy acts: a HoldNewRuns policy that keeps its hold (for a time, or until released) opens it now, so the hold outlives the criteria; one that
        // holds only while the criteria hold opens nothing. A policy that did not act stops the run: a hold that was meant to open is never assumed open or not.
        var policies = scope.ServiceProvider.GetRequiredService<IPolicies>();
        var actedOn = await Act(policies, request, subject, held, cancellationToken).ConfigureAwait(false);
        if (!actedOn.IsSuccess)
        {
            return actedOn.PassUp<PipelineRunStopCheck>();
        }

        if (held.Count > 0)
        {
            WaitEvaluationLog<WaitHoldGate>.RunStopped(_logger, request.PipelineName, held[0].EvaluationName, owner.Owner);
            return Result<PipelineRunStopCheck>.Succeeded(new PipelineRunStopCheck(true, held[0].EvaluationName, $"The server is not taking new runs: {held[0].Reason}"));
        }

        var open = await policies.HoldsAt(subject.Kind, subject.SubjectId, subject.TenantId, subject.At, cancellationToken).ConfigureAwait(false);
        if (open.IsCancelled) return open.PassUp<PipelineRunStopCheck>();
        if (!open.HasSucceeded(out var openValue) || openValue is not { } holds)
        {
            return open.Caused(WaitEvaluationLog<WaitHoldGate>.HoldsNotRead(_logger, request.PipelineName, subject.Kind.Name, open.CurrentMessage)).PassUp<PipelineRunStopCheck>();
        }

        if (holds.Count == 0)
        {
            return Result<PipelineRunStopCheck>.Succeeded(PipelineRunStopCheck.Open);
        }

        WaitEvaluationLog<WaitHoldGate>.RunHeldByOpenHold(_logger, request.PipelineName, holds[0].EvaluationName, subject.Kind.Name);
        return Result<PipelineRunStopCheck>.Succeeded(
            new PipelineRunStopCheck(true, holds[0].EvaluationName, $"The server is not taking new runs: a hold the evaluation '{holds[0].EvaluationName}' opened is still open"));
    }

    // Each matching rule's policy acts, in order; the first that did not act stops the check, a cancel as the cancel it is.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Act(IPolicies policies, PipelineExecutionRequest request, RunQueue subject, IReadOnlyList<EvaluationMatch> held, CancellationToken cancellationToken)
    {
        foreach (var match in held)
        {
            var acted = await policies.Act(
                match.PolicyId, new PolicyFiring<IEvaluationSubject>(subject, match.EvaluationName, match.RuleNumber, subject.Facts, match.Reason), cancellationToken).ConfigureAwait(false);
            if (acted.IsCancelled) return acted;
            if (!acted.IsSuccess)
            {
                return Failure.Combine([
                    Failure.From(WaitEvaluationLog<WaitHoldGate>.HoldPolicyNotActed(_logger, request.PipelineName, match.EvaluationName, match.RuleNumber, acted.CurrentMessage)),
                    acted,
                ]);
            }
        }

        return Result.Succeeded();
    }

    // A level's Owner is its kind alone for the server, and the kind, a colon and the name for a pipeline or a schedule.
    private static string KindOf(WaitEvaluationLayer owner)
    {
        var separator = owner.Owner.IndexOf(':', StringComparison.Ordinal);
        return separator < 0 ? owner.Owner : owner.Owner[..separator];
    }
}
