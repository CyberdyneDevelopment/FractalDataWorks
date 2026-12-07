using System.Collections.Generic;
using System.Linq;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Reqnroll;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Tests.Steps;

/// <summary>The steps of TypedEvaluations.feature: an evaluation seen as one kind of subject firing one escalation action.</summary>
[Binding]
internal sealed class TypedEvaluationSteps
{
    private readonly TypedEvaluationScenario _scenario;

    public TypedEvaluationSteps(TypedEvaluationScenario scenario) => _scenario = scenario;

    [Given("a {word} evaluation named {string} with these rules")]
    public void GivenAnEvaluationWithTheseRules(string kind, string name, DataTable rules) =>
        _scenario.Definition = new Evaluation<IEvaluation>(
            new StandInType(kind), name, true, false, new Dictionary<string, object?>(), [.. rules.Rows.Select(row => Rule(row["fires"]))]);

    [When("it is seen as a pipeline evaluation that stops a run")]
    public void WhenSeenAsAPipelineEvaluationThatStopsARun() =>
        Keep(EvaluationDefinitions.As(Definition(), new PipelineEvaluationSubjectKind(), new StopRunResultPolicy(), NullLogger.Instance));

    [When("it is seen as a pipeline evaluation that alerts")]
    public void WhenSeenAsAPipelineEvaluationThatAlerts() =>
        Keep(EvaluationDefinitions.As(Definition(), new PipelineEvaluationSubjectKind(), new AlertResultPolicy(), NullLogger.Instance));

    [When("it is seen as a pipeline evaluation that continues")]
    public void WhenSeenAsAPipelineEvaluationThatContinues() =>
        Keep(EvaluationDefinitions.As(Definition(), new PipelineEvaluationSubjectKind(), new ContinueResultPolicy(), NullLogger.Instance));

    [Then("the Continue policy asks for no escalation policy, no notification rules and does not act on a run")]
    public static void ThenTheContinuePolicyEscalatesNothing()
    {
        var policy = new ContinueResultPolicy();
        policy.NeedsPolicy.ShouldBeFalse();
        policy.NeedsNotificationRules.ShouldBeFalse();
        policy.ActsOnRun.ShouldBeFalse();
    }

    [Then("the view is made")]
    public void ThenTheViewIsMade() => _scenario.Last.ShouldNotBeNull().IsSuccess.ShouldBeTrue();

    [Then("the view is a pipeline evaluation that stops a run")]
    public void ThenTheViewIsAPipelineEvaluationThatStopsARun()
    {
        var view = _scenario.View.ShouldBeOfType<Evaluation<PipelineEvaluationSubjectKind, StopRunResultPolicy>>();
        view.Subject.Name.ShouldBe("Pipeline");
        view.Policy.Name.ShouldBe("StopRun");
    }

    [Then("the view keeps the name {string} and its {int} rules")]
    public void ThenTheViewKeepsTheNameAndItsRules(string name, int rules)
    {
        var view = _scenario.View.ShouldBeAssignableTo<IEvaluationDefinition>().ShouldNotBeNull();
        view.Name.ShouldBe(name);
        view.Rules.Count.ShouldBe(rules);
    }

    [Then("the view is refused with the code {string} naming the evaluation {string}")]
    public void ThenTheViewIsRefusedNamingTheEvaluation(string code, string evaluation)
    {
        var last = _scenario.Last.ShouldNotBeNull();
        last.IsSuccess.ShouldBeFalse();
        last.Code.ShouldNotBeNull().Name.ShouldBe(code);
        last.Details.ShouldNotBeNull().GetValue<string>("Evaluation").ShouldBe(evaluation);
    }

    [Then("the view is refused with the code {string} naming the evaluation {string} and the rule {int}")]
    public void ThenTheViewIsRefusedNamingTheEvaluationAndTheRule(string code, string evaluation, int rule)
    {
        ThenTheViewIsRefusedNamingTheEvaluation(code, evaluation);
        _scenario.Last.ShouldNotBeNull().Details.ShouldNotBeNull().GetValue<int>("Rule").ShouldBe(rule);
    }

    private IEvaluationDefinition Definition() => _scenario.Definition.ShouldNotBeNull();

    private void Keep<T>(IGenericResult<T> result)
    {
        _scenario.Last = result;
        _scenario.View = result.IsSuccess ? result.Value : null;
    }

    // An escalation that needs a policy names one; the check under test reads only which action a rule fires.
    private static EvaluationRule Rule(string fires) =>
        new(new FilterCondition { PropertyName = "consecutiveFailures", Operator = FilterOperators.ByName("GreaterThanOrEqual"), Value = 1 },
            fires, string.Equals(fires, "Alert", System.StringComparison.Ordinal) ? "Ops" : null, []);

    private sealed class StandInType : EvaluationTypeBase
    {
        public StandInType(string subjectKind) : base("StandIn" + subjectKind, "A type of the kind " + subjectKind + ", for a test.") => SubjectKind = subjectKind;

        public override string SubjectKind { get; }

        public override IReadOnlyList<EvaluationField> Fields { get; } = [new("consecutiveFailures", typeof(int), "runs", "Runs in a row that failed.")];
    }
}
