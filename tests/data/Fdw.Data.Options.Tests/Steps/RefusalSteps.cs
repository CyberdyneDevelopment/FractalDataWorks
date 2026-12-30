using Reqnroll;

namespace Fdw.Data.Options.Tests.Steps;

/// <summary>
/// The one step every feature uses to say a request was refused. It asserts the code's name and its number: where an earlier test asserted only
/// one of them, the other follows, because one code has one name and one number.
/// </summary>
[Binding]
internal sealed class RefusalSteps
{
    private readonly OptionScenario _scenario;

    public RefusalSteps(OptionScenario scenario) => _scenario = scenario;

    [Then("it is refused with the code {string} numbered {int}")]
    public void ItIsRefusedWithTheCode(string name, int number)
    {
        var result = _scenario.Last.ShouldNotBeNull();

        result.IsFailure.ShouldBeTrue();
        var code = result.Code.ShouldNotBeNull();
        code.Name.ShouldBe(name);
        code.Id.ShouldBe(number);
    }

    [Then("the refusal carries the option type {string} and the option {string}")]
    public void TheRefusalCarriesTheNamesThatWereAskedFor(string optionType, string option)
    {
        var details = _scenario.Last.ShouldNotBeNull().Details.ShouldNotBeNull();

        details.Data["OptionType"].ShouldBe(optionType);
        details.Data["Option"].ShouldBe(option);
    }
}
