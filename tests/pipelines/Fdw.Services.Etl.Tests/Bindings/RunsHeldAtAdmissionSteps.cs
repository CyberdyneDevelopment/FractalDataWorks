using System.Globalization;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Tests.Evaluations;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of RunsHeldAtAdmission.feature (FDW-3975, FDW-9493, FDW-9495): the real gate over evaluations of the run queue whose matching rules a scenario states, or over the
/// real runner and the real Waits evaluator when a scenario attaches a Waits evaluation, and policies that remember what acted and answer the holds a scenario opened, as of the
/// gate's clock.
/// </summary>
[Binding]
internal sealed class RunsHeldAtAdmissionSteps
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid AnotherTenant = Guid.Parse("11111111-1111-4111-8111-111111111112");
    private static readonly Guid PipelineId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid NightlyId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid HoldPolicyId = Guid.Parse("44444444-4444-4444-8444-444444444444");

    private readonly List<EvaluationMatch> _held = [];
    private readonly List<PipelineRunQueueEntry> _waiting = [];
    private readonly Clock _clock = new();
    private readonly Evaluations _evaluations;
    private readonly Policies _policies;
    private readonly RunQueueRunner _runner = new();
    private bool _real;
    private IGenericResult<PipelineRunStopCheck>? _check;

    public RunsHeldAtAdmissionSteps()
    {
        _evaluations = new Evaluations(_held);
        _policies = new Policies();
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    // Evaluations of the run queue whose matching rules the scenario states: they remember each subject asked about, and fail when the scenario says they cannot be read.
    private sealed class Evaluations(List<EvaluationMatch> held) : IEvaluations<RunQueue>
    {
        public Task<IGenericResult<IReadOnlyCollection<Guid>>> AttachedAmong(
            IEvaluationSubjectKind attachedAt, IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IGenericResult<IReadOnlyCollection<Guid>>>(GenericResult<IReadOnlyCollection<Guid>>.Success(subjectIds));

        public List<RunQueue> Asked { get; } = [];

        public bool Fails { get; set; }

        public Task<IGenericResult<EvaluationReport>> Judge(RunQueue subject, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The gate never judges.");

        public Task<IGenericResult<EvaluationReport>> Judge(RunQueue subject, IReadOnlyList<Evaluation<RunQueue>> evaluations, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The gate never judges.");

        public Task<IGenericResult<IReadOnlyList<Evaluation<RunQueue>>>> Attached(
            RunQueue subject, IEvaluationSubjectKind attachedAt, Guid attachedTo, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The gate reads no evaluations attached elsewhere.");

        public Task<IGenericResult<IReadOnlyList<EvaluationMatch>>> Holds(RunQueue subject, CancellationToken cancellationToken = default)
        {
            Asked.Add(subject);
            return Task.FromResult(Fails
                ? GenericResult<IReadOnlyList<EvaluationMatch>>.Failure(new GenericMessage("the evaluations cannot be read"))
                : GenericResult<IReadOnlyList<EvaluationMatch>>.Success([.. held]));
        }

        public Task<IGenericResult<IReadOnlyList<EvaluationMatch>>> Holds(RunQueue subject, IReadOnlyList<Evaluation<RunQueue>> evaluations, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The gate holds no evaluations of its own.");
    }

    private sealed class Policies : IPolicies
    {
        public List<string> Acted { get; } = [];

        public List<PolicyHold> Open { get; } = [];

        public HashSet<string> Refusing { get; } = new(StringComparer.Ordinal);

        public Task<IGenericResult> Act(Guid policyId, PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
        {
            if (Refusing.Contains(firing.EvaluationName))
            {
                return Task.FromResult(GenericResult.Failure(new GenericMessage($"the policy of '{firing.EvaluationName}' did not act")));
            }

            Acted.Add(firing.EvaluationName);
            return Task.FromResult(GenericResult.Success());
        }

        // The real runner reads the policy of a rule whose criteria hold, to see whether it holds at admission: every rule of these scenarios fires a HoldNewRuns policy.
        public Task<IGenericResult<Policy>> Get(Guid policyId, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<Policy>.Success(new Policy(policyId, "Hold new runs", PolicyTypes.ByName("HoldNewRuns"), PolicyTypes.ByName("HoldNewRuns").NewConfiguration())));

        public Task<IGenericResult<IReadOnlyList<PolicyHold>>> HoldsAt(IEvaluationSubjectKind subjectKind, Guid subjectId, Guid tenantId, DateTimeOffset at, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult<IReadOnlyList<PolicyHold>>.Success([.. Open.Where(hold =>
                hold.SubjectId == subjectId
                && string.Equals(hold.SubjectKind, subjectKind.Name, StringComparison.Ordinal)
                && hold.ReleasedAt is null
                && (hold.HeldUntil is not { } until || until > at))]));

        public Task<IGenericResult> CheckRules(IEvaluationType type, string evaluationName, IReadOnlyList<Guid> rulePolicies, CancellationToken cancellationToken = default) =>
            Task.FromResult(GenericResult.Success());

        public void Release(DateTimeOffset at)
        {
            for (var index = 0; index < Open.Count; index++)
            {
                Open[index] = Open[index] with { ReleasedBy = "a person", ReleasedAt = at };
            }
        }
    }

    private static PipelineRunQueueEntry Waiting(Guid pipelineId, Guid tenant, string? schedule = null, Guid? scheduleId = null) =>
        new(new PipelineRunIdentity(Guid.NewGuid(), pipelineId, "Any", tenant, schedule, scheduleId), DateTimeOffset.UnixEpoch, null, null);

    private async Task Arrive(Guid? tenant, string? schedule, Guid? scheduleId, string owner, string mode)
    {
        var evaluations = _real ? _runner.Evaluations(_policies) : _evaluations;
        var gate = new WaitHoldGate(
            WaitEvaluationKit.Scopes(null, services =>
            {
                services.AddScoped<IEvaluations<RunQueue>>(_ => evaluations);
                services.AddScoped<IPolicies>(_ => _policies);
            }),
            _clock);
        var request = new PipelineExecutionRequest
        {
            ExecutionId = Guid.NewGuid(), PipelineId = PipelineId, PipelineName = "Load", TriggerSource = "Api", ScheduleName = schedule, ScheduleId = scheduleId, TenantId = tenant,
            RunRoles = ["DataWriter"],
        };
        _check = await gate.Check(request, WaitEvaluationKit.Layer(owner, mode), new PipelineRunQueueSnapshot([], [.. _waiting]), TestContext.Current.CancellationToken);
    }

    [Given("the rule {string} holds")]
    public void TheRuleHolds(string evaluation) => _held.Add(new EvaluationMatch(evaluation, 1, HoldPolicyId, $"Rule 1 of evaluation '{evaluation}' matched"));

    [Given("the policy of {string} does not act")]
    public void ThePolicyDoesNotAct(string evaluation) => _policies.Refusing.Add(evaluation);

    [Given("{int} runs of {string} and {int} run of another pipeline wait")]
    public void RunsWait(int own, string pipeline, int others)
    {
        _waiting.AddRange(Enumerable.Range(0, own).Select(_ => Waiting(PipelineId, Tenant)));
        _waiting.AddRange(Enumerable.Range(0, others).Select(_ => Waiting(Guid.NewGuid(), Tenant)));
    }

    [Given("{int} run of {string} waits")]
    public void ARunWaits(int own, string pipeline) => _waiting.AddRange(Enumerable.Range(0, own).Select(_ => Waiting(PipelineId, Tenant)));

    [Given("these runs wait:")]
    public void TheseRunsWait(Table table)
    {
        var other = Guid.NewGuid();
        foreach (var row in table.Rows)
        {
            var schedule = row["schedule"] is { Length: > 0 } named ? named : null;
            _waiting.Add(Waiting(
                string.Equals(row["pipeline"], "Load", StringComparison.Ordinal) ? PipelineId : other,
                string.Equals(row["tenant"], "ours", StringComparison.Ordinal) ? Tenant : AnotherTenant,
                schedule,
                schedule is null ? null : NightlyId));
        }
    }

    [Given("a policy opened a hold on the Pipeline {string} for the evaluation {string} that ends in {int} minutes")]
    public void AHoldForATime(string pipeline, string evaluation, int minutes) =>
        _policies.Open.Add(new PolicyHold(Guid.NewGuid(), Tenant, HoldPolicyId, "Pipeline", PipelineId, evaluation, _clock.Now, _clock.Now.AddMinutes(minutes), null, null, "HoldNewRuns"));

    [Given("a policy opened a hold on the Pipeline {string} for the evaluation {string} that lasts until it is released")]
    public void AHoldUntilReleased(string pipeline, string evaluation) =>
        _policies.Open.Add(new PolicyHold(Guid.NewGuid(), Tenant, HoldPolicyId, "Pipeline", PipelineId, evaluation, _clock.Now, null, null, null, "HoldNewRuns"));

    [Given("the evaluations attached to the owner cannot be read")]
    public void TheEvaluationsCannotBeRead() => _evaluations.Fails = true;

    [Given("the Pipeline {string} states the Waits evaluation {string} that holds new runs at {int} waiting runs")]
    public void ThePipelineStatesAWaitsEvaluation(string pipeline, string evaluation, int atLeast)
    {
        _runner.Attach("Pipeline", PipelineId, Tenant, evaluation, HoldPolicyId, atLeast);
        _real = true;
    }

    [When("{int} minutes pass")]
    public void MinutesPass(int minutes) => _clock.Now = _clock.Now.AddMinutes(minutes);

    [When("the hold is released")]
    public void TheHoldIsReleased() => _policies.Release(_clock.Now);

    [When("a run of {string} arrives at the level {string} in the mode {string}")]
    public Task ARunArrives(string pipeline, string owner, string mode) => Arrive(Tenant, null, null, owner, mode);

    [When("a run of {string} fired by the schedule {string} arrives at the level {string} in the mode {string}")]
    public Task AScheduleRunArrives(string pipeline, string schedule, string owner, string mode) => Arrive(Tenant, schedule, NightlyId, owner, mode);

    [When("a run of {string} fired by the schedule {string} with no schedule Id arrives at the level {string} in the mode {string}")]
    public Task AScheduleRunWithNoIdArrives(string pipeline, string schedule, string owner, string mode) => Arrive(Tenant, schedule, null, owner, mode);

    [When("a run of {string} with no tenant arrives at the level {string} in the mode {string}")]
    public Task ARunWithNoTenantArrives(string pipeline, string owner, string mode) => Arrive(null, null, null, owner, mode);

    [Then("the run is taken")]
    public void TheRunIsTaken()
    {
        var check = Assert.IsAssignableFrom<IGenericResult<PipelineRunStopCheck>>(_check);
        Assert.True(check.IsSuccess, check.CurrentMessage);
        Assert.False(Assert.IsType<PipelineRunStopCheck>(check.Value).IsStopped);
    }

    [Then("the run is refused, naming {string}")]
    public void TheRunIsRefused(string evaluation)
    {
        var check = Assert.IsAssignableFrom<IGenericResult<PipelineRunStopCheck>>(_check);
        Assert.True(check.IsSuccess, check.CurrentMessage);
        var stopped = Assert.IsType<PipelineRunStopCheck>(check.Value);
        Assert.True(stopped.IsStopped);
        Assert.Equal(evaluation, stopped.Evaluation);
        Assert.Contains(evaluation, stopped.Reason, StringComparison.Ordinal);
    }

    [Then("nothing was asked")]
    public void NothingWasAsked() => Assert.Empty(_evaluations.Asked);

    [Then("the evaluations were asked about the {word} {string} with {int} waiting runs")]
    public void TheEvaluationsWereAsked(string kind, string name, int waiting)
    {
        var subject = _evaluations.Asked[^1];
        Assert.Equal(kind, subject.Kind.Name);
        Assert.Equal(name, subject.Name);
        Assert.Equal(Tenant, subject.TenantId);
        Assert.Equal(_clock.Now, subject.At);
        Assert.Equal(waiting, subject.WaitingRuns);
    }

    [Then("the policy of {string} acted once")]
    public void ThePolicyActedOnce(string evaluation) => Assert.Equal([evaluation], _policies.Acted);

    [Then("the check fails with the code {string}")]
    public void TheCheckFailsWithTheCode(string code)
    {
        var check = Assert.IsAssignableFrom<IGenericResult<PipelineRunStopCheck>>(_check);
        Assert.True(check.IsFailure);
        Assert.Equal(code, check.FirstFailureMessage()?.Code);
    }

    [Then("the check fails, naming {string}")]
    public void TheCheckFailsNaming(string named)
    {
        var check = Assert.IsAssignableFrom<IGenericResult<PipelineRunStopCheck>>(_check);
        Assert.True(check.IsFailure);
        Assert.Contains(named, check.CurrentMessage ?? string.Empty, StringComparison.Ordinal);
    }
}
