using System.Linq;
using Fdw.Data.Builders.Results;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Reqnroll;

namespace Fdw.Data.Builders.Tests.Steps;

/// <summary>The steps of BuilderResultCodes.feature: the catalog of builder result codes and the messages of three of its codes.</summary>
[Binding]
internal sealed class BuilderResultCodeSteps
{
    private readonly BuilderScenario _scenario;

    public BuilderResultCodeSteps(BuilderScenario scenario) => _scenario = scenario;

    [When("all the result codes of the builder catalog are listed")]
    public void AllTheCodesAreListed() => _scenario.Codes = BuilderResultCodes.All().Cast<IResultCode>().ToList();

    [When("the message of the result code {string} is formatted with these details:")]
    public void TheMessageIsFormatted(string codeName, Table table)
    {
        var details = ResultDetails.Create();
        foreach (var row in table.Rows)
        {
            details = details.With(row["detail"], row["value"]);
        }

        _scenario.Message = BuilderResultCodes.ByName(codeName).FormatMessage(details);
    }

    [Then("no two of them have the same name")]
    public void NoTwoHaveTheSameName() => _scenario.Codes.Select(code => code.Name).ToList().ShouldBeUnique();

    [Then("no two of them have the same event id")]
    public void NoTwoHaveTheSameEventId() => _scenario.Codes.Select(code => code.EventId).ToList().ShouldBeUnique();

    [Then("each code other than {string} has the code {string} followed by its number, an event id equal to its number and the domain {string}")]
    public void EachCodeFollowsTheCatalogRule(string exempt, string prefix, string domain)
    {
        foreach (var code in _scenario.Codes)
        {
            if (string.Equals(code.Name, exempt, System.StringComparison.Ordinal))
            {
                continue;
            }

            code.Code.ShouldBe($"{prefix}{code.Id}");
            code.EventId.ShouldBe(code.Id);
            code.Domain.ShouldBe(domain);
        }
    }

    [Then("the message is {string}")]
    public void TheMessageIs(string message) => _scenario.Message.ShouldBe(message);
}
