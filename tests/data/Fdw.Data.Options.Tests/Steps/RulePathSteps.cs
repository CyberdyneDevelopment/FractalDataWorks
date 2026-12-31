using System.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Data.Options.Tests.Steps;

/// <summary>The steps of RulePaths.feature: a stored rule path is resolved level by level to a kind, or refused with one code per reason.</summary>
[Binding]
internal sealed class RulePathSteps
{
    private readonly OptionScenario _scenario;

    public RulePathSteps(OptionScenario scenario) => _scenario = scenario;

    [Given("the rule path {string}")]
    public void GivenTheRulePath(string path) => _scenario.RulePath = path.Split(RulePaths.PathSeparator[0]);

    [Given("an empty rule path")]
    public void GivenAnEmptyRulePath() => _scenario.RulePath = [];

    [When("the path is resolved for the method {string}")]
    public void ThePathIsResolvedForTheMethod(string method)
    {
        var resolved = RulePaths.Resolve(NullLogger.Instance, _scenario.RulePath, method);

        _scenario.Resolved = resolved;
        _scenario.Results.Add(resolved.WithoutValue());
    }

    [Then("the path resolves")]
    public void ThePathResolves() => _scenario.Resolved.ShouldNotBeNull().IsSuccess.ShouldBeTrue();

    [Then("the path resolves to the In comparison, called by the method {string}")]
    public void ThePathResolvesToTheInComparison(string method)
    {
        var resolved = _scenario.Resolved.ShouldNotBeNull();

        resolved.HasSucceeded(out var resolvedValue).ShouldBeTrue();
        resolvedValue.ShouldBeOfType<InComparison>();
        resolvedValue!.Method.ShouldBe(method);
    }

    [Then("the kind takes from {int} to {word} values")]
    public void TheKindTakesFromTo(int minimum, string maximum)
    {
        var kind = _scenario.Resolved.ShouldNotBeNull().ShouldHaveSucceeded()!;
        int? expectedMaximum = null;
        if (!string.Equals(maximum, "any", System.StringComparison.Ordinal))
            expectedMaximum = int.Parse(maximum, System.Globalization.CultureInfo.InvariantCulture);

        kind.MinValues.ShouldBe(minimum);
        kind.MaxValues.ShouldBe(expectedMaximum);
    }

    [Then("the comparison layer holds the kinds {string}")]
    public static void TheComparisonLayerHoldsTheKinds(string kinds)
    {
        DataConfigurationRules.ByName("Comparison").ShouldBeOfType<ComparisonRuleLayer>();
        new ComparisonRuleLayer().Layers.Select(layer => layer.Name).ShouldBe(ListText.Values(kinds), ignoreOrder: true);
    }
}
