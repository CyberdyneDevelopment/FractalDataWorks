using Reqnroll;

namespace Fdw.Data.Importers.Abstractions.Tests.Steps;

/// <summary>The one step every feature uses to say a request was refused with a result code. It asserts the code's name only, as the earlier test did.</summary>
[Binding]
internal sealed class RefusalSteps
{
    private readonly ImporterScenario _scenario;

    public RefusalSteps(ImporterScenario scenario) => _scenario = scenario;

    [Then("it is refused with the code {string}")]
    public void ItIsRefusedWithTheCode(string name)
    {
        var result = _scenario.Checked.ShouldNotBeNull();

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Code.ShouldNotBeNull().Name.ShouldBe(name);
    }
}
