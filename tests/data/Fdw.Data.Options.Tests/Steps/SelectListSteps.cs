using System.Collections.Generic;
using Fdw.Results;
using Reqnroll;

namespace Fdw.Data.Options.Tests.Steps;

/// <summary>The steps of SelectListOption.feature: rows of the Include and Exclude options applied to a list of values.</summary>
[Binding]
internal sealed class SelectListSteps
{
    private static readonly IDataOption Include = DataOptions.ByName("SelectList").ByName("Include");

    private static readonly IDataOption Exclude = DataOptions.ByName("SelectList").ByName("Exclude");

    private readonly OptionScenario _scenario;

    public SelectListSteps(OptionScenario scenario) => _scenario = scenario;

    [Given("an empty list")]
    public void GivenAnEmptyList() => StartFrom([]);

    [Given("a list of {string}")]
    public void GivenAList(string values) => StartFrom(ListText.Values(values));

    [When("the value {string} is included")]
    public void TheValueIsIncluded(string value) => Apply(Include, "Include", value, _scenario.Current, true);

    [When("the value {string} is excluded")]
    public void TheValueIsExcluded(string value) => Apply(Exclude, "Exclude", value, _scenario.Current, true);

    [When("the value {string} is included by an inactive row")]
    public void TheValueIsIncludedByAnInactiveRow(string value) => Apply(Include, "Include", value, _scenario.Current, false);

    [When("the value {string} is excluded by an inactive row")]
    public void TheValueIsExcludedByAnInactiveRow(string value) => Apply(Exclude, "Exclude", value, _scenario.Current, false);

    [When("an inactive Include row carries no value")]
    public void AnInactiveIncludeRowCarriesNoValue() => Apply(Include, "Include", null, _scenario.Current, false);

    [When("an Include row and an Exclude row both carry no value")]
    public void BothCarryNoValue() => ApplyBothWith(null);

    [When("an Include row and an Exclude row both carry an empty value")]
    public void BothCarryAnEmptyValue() => ApplyBothWith(string.Empty);

    [When("an Include row and an Exclude row both carry a blank value")]
    public void BothCarryABlankValue() => ApplyBothWith("   ");

    [When("the value {string} is included and the value {string} is excluded, each applied to the list as it was given")]
    public void EachIsAppliedToTheGivenList(string included, string excluded)
    {
        Apply(Include, "Include", included, _scenario.Given, true);
        Apply(Exclude, "Exclude", excluded, _scenario.Given, true);
    }

    [Then("the list is {string}")]
    public void TheListIs(string values) => _scenario.Current.ShouldBe(ListText.Values(values), ignoreOrder: false);

    [Then("the list is empty")]
    public void TheListIsEmpty() => _scenario.Current.ShouldBeEmpty();

    [Then("the given list is still {string}")]
    public void TheGivenListIsStill(string values) => _scenario.Given.ShouldBe(ListText.Values(values), ignoreOrder: false);

    [Then("both are refused with the code {string} numbered {int}")]
    public void BothAreRefusedWithTheCode(string name, int number)
    {
        _scenario.Results.Count.ShouldBe(2);
        foreach (var result in _scenario.Results)
        {
            result.IsFailure.ShouldBeTrue();
            var code = result.Code.ShouldNotBeNull();
            code.Name.ShouldBe(name);
            code.Id.ShouldBe(number);
        }
    }

    [Then("the row is not refused")]
    public void TheRowIsNotRefused() => _scenario.Last.ShouldNotBeNull().IsSuccess.ShouldBeTrue();

    [Then("the outcome names the option type {string} and the option {string}")]
    public void TheOutcomeNamesTheOptionTypeAndTheOption(string optionType, string option)
    {
        var outcome = _scenario.Outcome.ShouldNotBeNull();

        outcome.OptionType.ShouldBe(optionType);
        outcome.Option.ShouldBe(option);
    }

    [Then("Include applies before Exclude")]
    public static void IncludeAppliesBeforeExclude() => Include.ApplyOrder.ShouldBeLessThan(Exclude.ApplyOrder);

    private void StartFrom(IReadOnlyList<string> values)
    {
        _scenario.Given = values;
        _scenario.Current = values;
    }

    private void ApplyBothWith(string? value)
    {
        Apply(Include, "Include", value, [], true);
        Apply(Exclude, "Exclude", value, ["A"], true);
    }

    private void Apply(IDataOption option, string name, string? value, IReadOnlyList<string> list, bool isActive) =>
        _scenario.Record(option.Apply(new DataOptionContext("Store", "Container", "Column", "SelectList", name, value, isActive, list)));
}
