using System.Linq;
using Reqnroll;

namespace Fdw.Data.Options.Tests.Steps;

/// <summary>The steps of DataOptions.feature: the option types are asked for their options, and a stored row is applied from its text alone.</summary>
[Binding]
internal sealed class DataOptionSteps
{
    private readonly OptionScenario _scenario;

    public DataOptionSteps(OptionScenario scenario) => _scenario = scenario;

    [Given("a stored row of the option type {string} and the option {string}")]
    public void GivenAStoredRow(string optionType, string option) => _scenario.Row = Row(optionType, option, null);

    [Given("a stored row of the option type {string} and the option {string} with the value {string}")]
    public void GivenAStoredRowWithTheValue(string optionType, string option, string value) =>
        _scenario.Row = Row(optionType, option, value);

    [When("the options of the option type {string} are listed")]
    public void TheOptionsAreListed(string optionType) =>
        _scenario.Listed = [.. DataOptions.ByName(optionType).Options.Select(option => option.Name)];

    [When("the row is applied")]
    public void TheRowIsApplied()
    {
        var row = _scenario.Row.ShouldNotBeNull();

        _scenario.Record(DataOptions.ByName(row.OptionType).ByName(row.Option).Apply(row));
    }

    [Then("the options are {string}, in any order")]
    public void TheOptionsAre(string options) => _scenario.Listed.ShouldBe(ListText.Values(options), ignoreOrder: true);

    private static DataOptionContext Row(string optionType, string option, string? value) =>
        new("Store", "Container", "Column", optionType, option, value, true, []);
}
