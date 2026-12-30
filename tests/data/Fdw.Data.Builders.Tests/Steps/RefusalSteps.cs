using Reqnroll;

namespace Fdw.Data.Builders.Tests.Steps;

/// <summary>
/// The steps every feature uses to say what became of a build. The old tests asserted only whether the build succeeded, except one that also
/// asserted the code's text, so there are two refusal steps: one that asserts the refusal alone and one that asserts the code's text too.
/// </summary>
[Binding]
internal sealed class RefusalSteps
{
    private readonly BuilderScenario _scenario;

    public RefusalSteps(BuilderScenario scenario) => _scenario = scenario;

    [Then("the build is accepted")]
    public void TheBuildIsAccepted() => _scenario.Last.ShouldNotBeNull().IsSuccess.ShouldBeTrue();

    [Then("the build is refused")]
    public void TheBuildIsRefused() => _scenario.Last.ShouldNotBeNull().IsSuccess.ShouldBeFalse();

    [Then("the build is refused with the code {string}")]
    public void TheBuildIsRefusedWithTheCode(string code)
    {
        var result = _scenario.Last.ShouldNotBeNull();

        result.IsSuccess.ShouldBeFalse();
        result.Code!.Code.ShouldBe(code);
    }
}
