using System.Linq;
using System.Threading.Tasks;
using Fdw.Services.Authentication.Abstractions.Security;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of ALiveCopyThatCannotReachItsStoreDoesNotStart.feature (FDW-8827): what the host's start work gave back, which the platform's Initialize phase acts on. What a scenario
/// holds is <see cref="StandbyCopyScenario"/>.
/// </summary>
[Binding]
internal sealed class StartWorkSteps(StandbyCopyScenario scenario)
{
    [Given("the stored runs cannot be read")]
    public void GivenStoreCannotBeRead() => scenario.StoreCannotBeRead();

    [Given("the claim procedure cannot be asked")]
    public void GivenClaimsCannotBeAsked() => scenario.ClaimsCannotBeAsked();

    [Given("the claim procedure can be asked at the first sweep only")]
    public void GivenClaimsAskedAtTheFirstSweepOnly() => scenario.ClaimsCanBeAskedAtTheFirstSweepOnly();

    [When("the first sweep is made as the host starts")]
    public Task WhenTheFirstSweepIsMade() => scenario.StartSweepWork();

    [Then("the start work was done")]
    public void ThenDone() => scenario.Started.ShouldNotBeNull().IsSuccess.ShouldBeTrue();

    [Then("the first sweep was made as the system")]
    public void ThenSweptAsTheSystem() => scenario.SweptAs.ShouldBeOfType<SystemAuthenticationContext>();

    [Then("the start work failed and its first message is {string}")]
    public void ThenFailed(string code)
    {
        var started = scenario.Started.ShouldNotBeNull();
        started.IsFailure.ShouldBeTrue();
        started.Messages[0].Code.ShouldBe(code);
    }

    [Then("the store's own failure {string} follows it")]
    public void ThenStoreFailureFollows(string code) => scenario.Started.ShouldNotBeNull().Messages.Select(message => message.Code).ShouldContain(code);
}
