using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Data.Options.Tests.Steps;

/// <summary>The steps of ComparisonKinds.feature: a comparison kind adds conditions to a filter, one kind at a time.</summary>
[Binding]
internal sealed class ComparisonSteps
{
    private readonly OptionScenario _scenario;

    public ComparisonSteps(OptionScenario scenario) => _scenario = scenario;

    [Given("a filter with no conditions")]
    public void GivenAFilterWithNoConditions() => _scenario.Filter = new FilterExpression();

    [When("the {word} comparison is added on the field {string} with the number {int}")]
    public void AddedWithTheNumber(string kind, string field, int number) =>
        Keep(Kind(kind).To(NullLogger.Instance, _scenario.Filter, field, number));

    [When("the {word} comparison is added on the field {string} with the text {string}")]
    public void AddedWithTheText(string kind, string field, string text) =>
        Keep(Kind(kind).To(NullLogger.Instance, _scenario.Filter, field, text));

    [When("the {word} comparison is added on the field {string} with the list {string}")]
    public void AddedWithTheList(string kind, string field, string list) =>
        Keep(Kind(kind).To(NullLogger.Instance, _scenario.Filter, field, ListText.Values(list)));

    [When("the {word} comparison is added on the field {string} with an empty list")]
    public void AddedWithAnEmptyList(string kind, string field) =>
        Keep(Kind(kind).To(NullLogger.Instance, _scenario.Filter, field, Array.Empty<string>()));

    [When("the {word} comparison is added on the field {string} with the low {int} and the high {int}")]
    public void AddedWithTheLowAndTheHigh(string kind, string field, int low, int high) =>
        Keep(Kind(kind).To(NullLogger.Instance, _scenario.Filter, field, low, high));

    [Then("the comparison is accepted")]
    public void TheComparisonIsAccepted() => _scenario.Last.ShouldNotBeNull().IsSuccess.ShouldBeTrue();

    [Then("the filter holds one condition on the field {string} with the operator {string} and the number {int}")]
    public void TheFilterHoldsOneConditionWithTheNumber(string field, string expectedOperator, int number)
    {
        var condition = _scenario.Filter.Root.ShouldBeOfType<FilterCondition>();

        condition.PropertyName.ShouldBe(field);
        condition.Operator.Name.ShouldBe(expectedOperator);
        condition.Value.ShouldBe(number);
    }

    [Then("the filter holds one condition with the operator {string} and the list {string}")]
    public void TheFilterHoldsOneConditionWithTheList(string expectedOperator, string list)
    {
        var condition = _scenario.Filter.Root.ShouldBeOfType<FilterCondition>();

        condition.Operator.Name.ShouldBe(expectedOperator);
        ((IEnumerable<object?>)condition.Value!).ShouldBe(ListText.Values(list), ignoreOrder: false);
    }

    [Then("the filter holds one group of a {string} condition on {int} and a {string} condition on {int}")]
    public void TheFilterHoldsOneGroupOfTwoNumberedConditions(string lowOperator, int low, string highOperator, int high)
    {
        var group = _scenario.Filter.Root.ShouldBeOfType<FilterGroup>();

        group.Nodes.Count.ShouldBe(2);
        var first = group.Nodes[0].ShouldBeOfType<FilterCondition>();
        var second = group.Nodes[1].ShouldBeOfType<FilterCondition>();
        first.Operator.Name.ShouldBe(lowOperator);
        first.Value.ShouldBe(low);
        second.Operator.Name.ShouldBe(highOperator);
        second.Value.ShouldBe(high);
    }

    [Then("the filter holds one group of two conditions")]
    public void TheFilterHoldsOneGroupOfTwoConditions() =>
        _scenario.Filter.Root.ShouldBeOfType<FilterGroup>().Nodes.Count.ShouldBe(2);

    [Then("the filter holds no condition")]
    public void TheFilterHoldsNoCondition() => _scenario.Filter.Root.ShouldBeNull();

    private static IRuleKind<FilterExpression> Kind(string name) =>
        (IRuleKind<FilterExpression>)RulePaths.Resolve(NullLogger.Instance, ["DataConfigurationRules", "Comparison", name], "To").ShouldHaveSucceeded()!;

    /// <summary>Keeps the result, and when the kind accepted the request, makes the filter it answered the one the next step adds to.</summary>
    private void Keep(Result<FilterExpression> result)
    {
        _scenario.Results.Add(result.WithoutValue());
        if (result.HasSucceeded(out var resultValue))
            _scenario.Filter = resultValue!;
    }
}
