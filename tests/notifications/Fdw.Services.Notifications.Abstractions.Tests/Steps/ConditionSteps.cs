using Reqnroll;

namespace Fdw.Services.Notifications.Abstractions.Tests.Steps;

/// <summary>The steps every rule feature shares: how long a run lasted, the threshold, negating the rule, evaluating it and what it answered, or the code it was refused with.</summary>
[Binding]
internal sealed class ConditionSteps
{
    private readonly NotificationScenario _scenario;

    public ConditionSteps(NotificationScenario scenario) => _scenario = scenario;

    [Given("the run lasted {int} minutes")]
    public void TheRunLastedMinutes(int minutes) => _scenario.Context.Duration = TimeSpan.FromMinutes(minutes);

    [Given("the threshold is {int}")]
    public void TheThresholdIs(int threshold) => _scenario.Context.Threshold = threshold;

    [Given("the rule is negated")]
    public void TheRuleIsNegated() => _scenario.Context.IsNegated = true;

    [When("the rule is evaluated")]
    public void TheRuleIsEvaluated() => _scenario.Answer = _scenario.Rule.ShouldNotBeNull().Evaluate(_scenario.Context, _scenario.Logger);

    [Then("the rule fires")]
    public void TheRuleFires()
    {
        var answer = _scenario.Answer.ShouldNotBeNull();

        answer.HasSucceeded(out var answerValue).ShouldBeTrue();
        answerValue.ShouldBeTrue();
        _scenario.Logger.Entries.ShouldBeEmpty();
    }

    [Then("the rule is refused with the code {string} for its missing {string}")]
    public void TheRuleIsRefusedWithTheCode(string code, string missing) => RefusalDetails(code).Values.ShouldContain(missing);

    [Then("the rule is refused with the code {string} for the operator {string}")]
    public void TheRuleIsRefusedForTheOperator(string code, string operatorName) => RefusalDetails(code)["Operator"].ShouldBe(operatorName);

    [Then("the rule is refused with the code {string} because the {string} is a number and the {string} is text")]
    public void TheRuleIsRefusedForANumberAgainstAText(string code, string number, string text)
    {
        var details = RefusalDetails(code);

        details["Number"].ShouldBe(number);
        details["Text"].ShouldBe(text);
    }

    [Then("the rule does not fire")]
    public void TheRuleDoesNotFire()
    {
        var answer = _scenario.Answer.ShouldNotBeNull();

        _scenario.Logger.Entries.ShouldBeEmpty();

        answer.HasSucceeded(out var answerValue).ShouldBeTrue();
        answerValue.ShouldBeFalse();
    }

    // The details of a refusal, once it is shown to be one, to carry the code and to say which rule refused.
    private IReadOnlyDictionary<string, object?> RefusalDetails(string code)
    {
        var answer = _scenario.Answer.ShouldNotBeNull();

        answer.IsSuccess.ShouldBeFalse();
        answer.Code.ShouldNotBeNull().Code.ShouldBe(code);

        // The refusal wrote its line where it was made: one entry, whose event is the code.
        _scenario.Logger.Entries.ShouldHaveSingleItem().Event.Name.ShouldBe(code);

        var details = answer.Details.ShouldNotBeNull().Data;

        details["Rule"].ShouldBe(_scenario.Rule.ShouldNotBeNull().Name);

        return details;
    }
}
