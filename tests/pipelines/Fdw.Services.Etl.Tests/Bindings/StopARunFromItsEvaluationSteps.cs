using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Tests.Evaluations;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of StopARunFromItsEvaluation.feature (FDW-9496): one component evaluated in a run this host holds, by the real runner over a ComponentIo evaluation, whose
/// rule fires the real StopRun policy through the real run stopper.
/// </summary>
[Binding]
internal sealed class StopARunFromItsEvaluationSteps : IDisposable
{
    private static readonly Guid Tenant = Guid.Parse("77777777-7777-4777-8777-777777777771");
    private static readonly Guid ComponentId = Guid.Parse("77777777-7777-4777-8777-777777777772");
    private static readonly Guid StopPolicyId = Guid.Parse("77777777-7777-4777-8777-777777777773");

    private readonly PipelineRunControl _control = new();
    private readonly CancellationTokenSource _stopping = new();
    private readonly ComponentRunRunner _runner = new();
    private PipelineRunHandle? _run;
    private RejectingComponent? _component;
    private int _rows;
    private Evaluated? _judged;

    // The StopRun policy every rule of these scenarios fires, built by its real factory over the real stopper of this host's runs.
    private sealed class Policies(PipelineRunControl control) : IPolicies
    {
        private readonly StopRunPolicyConfiguration _stop = new() { Id = StopPolicyId, Name = "stop-the-run", Domain = "Policy", Implementation = "StopRun" };

        public async Task<Result> Act(Guid policyId, PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
        {
            var built = new StopRunPolicyFactory(NullLogger<StopRunPolicyFactory>.Instance, new EvaluationRunStopper(control)).Create(_stop);
            return built.HasSucceeded(out var builtValue) && builtValue is { } policy ? await policy.Act(firing, cancellationToken) : built.WithoutValue();
        }

        public Task<Result<Policy>> Get(Guid policyId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<Policy>.Succeeded(new Policy(policyId, _stop.Name, PolicyTypes.ByName("StopRun"), _stop)));

        public Task<Result<IReadOnlyList<PolicyHold>>> HoldsAt(IEvaluationSubjectKind subjectKind, Guid subjectId, Guid tenantId, DateTimeOffset at, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<IReadOnlyList<PolicyHold>>.Succeeded([]));

        public Task<Result> CheckRules(IEvaluationType type, string evaluationName, IReadOnlyList<Guid> rulePolicies, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Succeeded());
    }

    private PipelineRunHandle Run() => Assert.IsType<PipelineRunHandle>(_run);

    private IReadOnlyList<EvaluationFired> Fired() => Assert.IsType<Evaluated>(_judged) switch
    {
        Met => [],
        Unmet unmet => unmet.Fired,
        Failure failure => throw new InvalidOperationException(failure.CurrentMessage),
        Cancelled => throw new InvalidOperationException("The evaluation was cancelled."),
    };

    public void Dispose()
    {
        _run?.Dispose();
        _stopping.Dispose();
    }

    [Given("a run held by this host")]
    public void ARunHeldByThisHost() => _run = _control.Register(Guid.NewGuid(), _stopping.Token);

    [Given("the component {string} has the ComponentIo evaluation {string} that stops the run when it passes on fewer than {int} rows")]
    public void TheComponentHasAStopEvaluation(string component, string evaluation, int fewerThan) => _runner.Attach(ComponentId, Tenant, evaluation, StopPolicyId, fewerThan);

    [Given("the held run's component reads {int} rows, passes {int} on and rejects {int}")]
    public void AComponentThatRejects(int read, int passed, int rejected)
    {
        Assert.Equal(read, passed + rejected);
        _rows = read;
        _component = new RejectingComponent(rejected);
    }

    [When("the component is evaluated in the held run")]
    public async Task TheComponentIsEvaluated() =>
        _judged = await Assert.IsType<RejectingComponent>(_component).Evaluate(
            new ListPorts(_rows), new ComponentRunSubject(ComponentId, "load/check", Tenant, Run().ExecutionId, DateTimeOffset.UnixEpoch),
            _runner.Evaluations(new Policies(_control)), NullLogger<StopARunFromItsEvaluationSteps>.Instance, TestContext.Current.CancellationToken);

    [Then("what fired is {string}, rule {int}, of the policy {string} of the type {string}")]
    public void WhatFiredIs(string evaluation, int rule, string policy, string type)
    {
        var fired = Assert.Single(Fired());
        Assert.Equal((evaluation, rule, StopPolicyId, policy, type), (fired.EvaluationName, fired.RuleNumber, fired.PolicyId, fired.PolicyName, fired.PolicyType));
        Assert.True(fired.Result.IsSuccess, fired.Result.CurrentMessage);
    }

    [Then("nothing fired")]
    public void NothingFired() => Assert.Empty(Fired());

    [Then("the held run was stopped for its evaluation, giving the reason of rule {int} of {string}")]
    public void TheRunWasStopped(int rule, string evaluation)
    {
        Assert.True(Run().IsEvaluationStopped);
        Assert.True(Run().Token.IsCancellationRequested);
        Assert.StartsWith($"Rule {rule} of evaluation '{evaluation}' matched", Run().EvaluationReason, StringComparison.Ordinal);
    }

    [Then("the held run was not stopped")]
    public void TheRunWasNotStopped()
    {
        Assert.False(Run().IsEvaluationStopped);
        Assert.False(Run().Token.IsCancellationRequested);
    }
}
