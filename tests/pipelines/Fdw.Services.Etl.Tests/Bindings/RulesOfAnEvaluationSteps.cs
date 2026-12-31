using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Tests.Evaluations;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of RulesOfAnEvaluation.feature (FDW-9589): the real runner of a pipeline's PipelineRun evaluations, each built by the real factory, judging a run of the
/// pipeline after the failures in a row a scenario states, and firing the tenant's policies, which act as the scenario says.
/// </summary>
[Binding]
internal sealed class RulesOfAnEvaluationSteps
{
    private static readonly Guid Tenant = new("aaaaaaaa-0000-0000-0000-000000009589");
    private static readonly Guid PipelineId = new("cccccccc-0000-0000-0000-000000009589");
    private static readonly Guid ElsewhereId = new("cccccccc-0000-0000-0000-000000009590");
    private static readonly DateTimeOffset Changed = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly PipelineRunRunner _runner = new();
    private readonly Policies _policies = new();
    private readonly History _history = new();
    private readonly List<int> _firedInTurn = [];
    private GraphPipelineConfiguration? _pipeline;
    private IEvaluations<PipelineRun>? _evaluations;
    private Result<EvaluationReport>? _report;
    private Result<IReadOnlyList<EvaluationMatch>>? _held;

    private sealed class Configurations(GraphPipelineConfiguration pipeline) : IPipelineFailureConfigurations
    {
        public Task<Result<GraphPipelineConfiguration?>> Read(Guid pipelineId, CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<GraphPipelineConfiguration?>>(Result<GraphPipelineConfiguration?>.Succeeded(pipeline));

        public Task<Result> Disable(GraphPipelineConfiguration pipeline, CancellationToken cancellationToken = default) =>
            Task.FromResult<Result>(Failure.From(new GenericMessage("a judgment never disables a pipeline itself")));
    }

    // The pipeline's runs since its last change, newest first; a scenario that judges in turn changes them between judgments.
    private sealed class History : IPipelineRunHistory
    {
        public IReadOnlyList<PipelineRunOutcome> NewestFirst { get; set; } = [];

        public Task<Result<IReadOnlyList<PipelineRunOutcome>>> Page(Guid tenantId, string pipelineName, int skip, int take, CancellationToken cancellationToken = default) =>
            Task.FromResult<Result<IReadOnlyList<PipelineRunOutcome>>>(Result<IReadOnlyList<PipelineRunOutcome>>.Succeeded([.. NewestFirst.Skip(skip).Take(take)]));
    }

    // The tenant's policies: each acts when it is fired, and is refused when a scenario says it cannot act. A rule that refers to a policy not here reads none.
    private sealed class Policies : IPolicies
    {
        public Dictionary<string, Policy> Named { get; } = new(StringComparer.Ordinal);

        public HashSet<Guid> CannotAct { get; } = [];

        public List<(string Policy, int Rule, string Evaluation, string Kind, string Subject)> Acted { get; } = [];

        public Task<Result> Act(Guid policyId, PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
        {
            Acted.Add((Named.Values.Single(policy => policy.Id == policyId).Name, firing.RuleNumber, firing.EvaluationName, firing.Subject.Kind.Name, firing.Subject.Name));
            return Task.FromResult(CannotAct.Contains(policyId) ? Failure.From(new GenericMessage("the policy cannot act")) : Result.Succeeded());
        }

        public Task<Result<Policy>> Get(Guid policyId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Named.Values.FirstOrDefault(policy => policy.Id == policyId) is { } found
                ? Result<Policy>.Succeeded(found)
                : Failure.From(new GenericMessage($"no policy has the Id {policyId:D}")));

        public Task<Result<IReadOnlyList<PolicyHold>>> HoldsAt(IEvaluationSubjectKind subjectKind, Guid subjectId, Guid tenantId, DateTimeOffset at, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<IReadOnlyList<PolicyHold>>.Succeeded([]));

        public Task<Result> CheckRules(IEvaluationType type, string evaluationName, IReadOnlyList<Guid> rulePolicies, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Succeeded());
    }

    private GraphPipelineConfiguration Pipeline() => Assert.IsType<GraphPipelineConfiguration>(_pipeline);

    private IEvaluations<PipelineRun> Evaluations() => _evaluations ??= _runner.Evaluations(_policies, new Configurations(Pipeline()), _history);

    private EvaluationReport Report() => Assert.IsType<EvaluationReport>(_report is { } report && report.HasSucceeded(out var reportValue) ? reportValue : null);

    private IReadOnlyList<EvaluationMatch> Held()
    {
        Assert.True(_held?.IsSuccess, _held?.CurrentMessage);
        return Assert.IsAssignableFrom<IReadOnlyList<EvaluationMatch>>(_held is { } held && held.HasSucceeded(out var heldValue) ? heldValue : null);
    }

    // The run judged: the newest of the pipeline's runs, which failed.
    private PipelineRun Run() =>
        new(PipelineId, Pipeline().Name, Tenant, Guid.NewGuid(), Changed.AddDays(1), "Failed", null, null, null, null, null, null, null, null, string.Empty);

    // A policy a rule refers to by its name: the tenant's, or one no policy has, which the rule's policy then cannot be read as.
    private Guid PolicyId(string name) => _policies.Named.TryGetValue(name, out var policy) ? policy.Id : Guid.NewGuid();

    // The failures in a row before the run judged, each ten minutes after the one before it and all after the pipeline's last change.
    private void FailedInARow(int count, string? category) =>
        _history.NewestFirst = [.. Enumerable.Range(0, count).Select(index => new PipelineRunOutcome(
            Guid.NewGuid(), Changed.AddMinutes((count - index) * 10), false, true, category, category is null ? null : "FDW-20000", null))];

    private void Attach(Guid subjectId, string name, bool isEnabled, bool firesOnEntry, DataTable rules) =>
        _ = _runner.Attach(
            subjectId, Tenant, name, ["Failed"], isEnabled, firesOnEntry,
            [.. rules.Rows.Select(row => new PipelineRunRule(row["field"], row["comparison"], row["value"], row["type"], PolicyId(row["policy"])))]);

    private async Task Judge(int failures, string? category)
    {
        FailedInARow(failures, category);
        _report = await Evaluations().Judge(Run(), TestContext.Current.CancellationToken);
    }

    [Given("the judged pipeline {string}")]
    public void TheJudgedPipeline(string name) => _pipeline = new GraphPipelineConfiguration { Id = PipelineId, Name = name, IsEnabled = true, ModifyDate = Changed };

    [Given("the tenant's policies:")]
    public void TheTenantsPolicies(DataTable policies)
    {
        foreach (var row in policies.Rows)
        {
            _policies.Named[row["name"]] = new Policy(Guid.NewGuid(), row["name"], PolicyTypes.ByName(row["type"]), PolicyTypes.ByName(row["type"]).NewConfiguration());
        }
    }

    [Given("the policy {string} cannot act")]
    public void ThePolicyCannotAct(string name) => _policies.CannotAct.Add(_policies.Named[name].Id);

    [Given("the pipeline's evaluation {string} with these rules:")]
    public void TheEvaluation(string name, DataTable rules) => Attach(PipelineId, name, true, false, rules);

    [Given("the pipeline's switched-off evaluation {string} with these rules:")]
    public void TheSwitchedOffEvaluation(string name, DataTable rules) => Attach(PipelineId, name, false, false, rules);

    [Given("the pipeline's evaluation {string}, which fires on entry, with these rules:")]
    public void TheEvaluationThatFiresOnEntry(string name, DataTable rules) => Attach(PipelineId, name, true, true, rules);

    [Given("the evaluation {string}, not attached to the pipeline, with these rules:")]
    public void TheEvaluationNotAttached(string name, DataTable rules) => Attach(ElsewhereId, name, true, false, rules);

    [When("the pipeline is judged after {int} failed run(s) in a row")]
    public Task ThePipelineIsJudged(int failures) => Judge(failures, "Validation");

    [When("the pipeline is judged after {int} failed run in a row that recorded no category")]
    public Task ThePipelineIsJudgedWithNoCategory(int failures) => Judge(failures, null);

    [When("the pipeline is judged after these failed runs in a row, in turn: {string}")]
    public async Task ThePipelineIsJudgedInTurn(string failures)
    {
        foreach (var count in failures.Split(',', StringSplitOptions.TrimEntries).Select(text => int.Parse(text, CultureInfo.InvariantCulture)))
        {
            await Judge(count, "Validation");
            _firedInTurn.Add(Report().Fired.Count);
        }
    }

    [When("the pipeline is judged by {string} alone after {int} failed run in a row")]
    public async Task ThePipelineIsJudgedBySuppliedAlone(string name, int failures)
    {
        FailedInARow(failures, "Validation");
        var run = Run();
        var supplied = await Evaluations().Attached(run, EvaluationSubjectKinds.ByName("Pipeline"), ElsewhereId, TestContext.Current.CancellationToken);
        Assert.True(supplied.IsSuccess, supplied.CurrentMessage);
        _report = await Evaluations().Judge(
            run, [.. Assert.IsAssignableFrom<IReadOnlyList<Evaluation<PipelineRun>>>(supplied.ShouldHaveSucceeded()).Where(evaluation => string.Equals(evaluation.Name, name, StringComparison.Ordinal))],
            TestContext.Current.CancellationToken);
    }

    [When("the rules of the pipeline that hold at admission are asked for after {int} failed run(s) in a row")]
    public async Task TheRulesThatHoldAreAskedFor(int failures)
    {
        FailedInARow(failures, "Validation");
        _held = await Evaluations().Holds(Run(), TestContext.Current.CancellationToken);
    }

    [Then("{int} of the pipeline's evaluations is/are judged")]
    public void EvaluationsAreJudged(int count)
    {
        Assert.True(_report?.IsSuccess, _report?.CurrentMessage);
        Assert.Equal(count, Report().EvaluationsJudged);
    }

    [Then("the rules fired for the pipeline are:")]
    public void TheRulesFiredAre(DataTable fired) =>
        Assert.Equal(
            fired.Rows.Select(row => (int.Parse(row["rule"], CultureInfo.InvariantCulture), row["policy"], row["type"], row["answer"])).ToList(),
            Report().Fired.Select(rule => (rule.RuleNumber, rule.PolicyName, rule.PolicyType, rule.Result.IsSuccess ? "taken" : "refused")).ToList());

    [Then("no rule fired for the pipeline")]
    public void NoRuleFired() => Assert.Empty(Report().Fired);

    [Then("no policy acted for the pipeline")]
    public void NoPolicyActed() => Assert.Empty(_policies.Acted);

    [Then("the policy {string} acted for the rule {int} of {string} on the {word} {string}")]
    public void ThePolicyActedFor(string policy, int rule, string evaluation, string kind, string subject) =>
        Assert.Contains((policy, rule, evaluation, kind, subject), _policies.Acted);

    [Then("the policy {string} acted {int} times for the pipeline")]
    public void ThePolicyActedTimes(string policy, int times) =>
        Assert.Equal(times, _policies.Acted.Count(acted => string.Equals(acted.Policy, policy, StringComparison.Ordinal)));

    [Then("the rule {int} of {string} is not measured, missing {string}")]
    public void TheRuleIsNotMeasured(int rule, string evaluation, string field)
    {
        var missed = Assert.Single(Report().NotMeasured);
        Assert.Equal((evaluation, rule), (missed.EvaluationName, missed.RuleNumber));
        Assert.Equal(field, Assert.Single(missed.Fields));
    }

    [Then("the rule {int} of {string} fired and its policy could not be read")]
    public void ThePolicyCouldNotBeRead(int rule, string evaluation)
    {
        var fired = Assert.Single(Report().Fired);
        Assert.Equal((evaluation, rule, string.Empty), (fired.EvaluationName, fired.RuleNumber, fired.PolicyName));
        Assert.True(fired.Result.IsFailure);
    }

    [Then("the rules fired for the pipeline in turn are {string}")]
    public void TheRulesFiredInTurn(string counts) =>
        Assert.Equal(counts.Split(',', StringSplitOptions.TrimEntries).Select(text => int.Parse(text, CultureInfo.InvariantCulture)), _firedInTurn);

    [Then("the rules of {string} that hold are {string}")]
    public void TheRulesThatHold(string evaluation, string rules)
    {
        Assert.Equal(
            rules.Split(',', StringSplitOptions.TrimEntries).Select(text => (evaluation, int.Parse(text, CultureInfo.InvariantCulture))).ToList(),
            Held().Select(match => (match.EvaluationName, match.RuleNumber)).ToList());
    }

    [Then("no rule of the pipeline holds")]
    public void NoRuleHolds() => Assert.Empty(Held());
}
