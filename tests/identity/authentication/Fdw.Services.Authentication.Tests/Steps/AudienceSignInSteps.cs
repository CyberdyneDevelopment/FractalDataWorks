using System.Threading.Tasks;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>The steps of AudienceSignIns.feature: what an audience change does to the sign-ins a user already has (FDW-8366).</summary>
[Binding]
internal sealed class AudienceSignInSteps
{
    private readonly AudienceSignInScenario _scenario;

    public AudienceSignInSteps(AudienceSignInScenario scenario) => _scenario = scenario;

    [Given("the signed-in user {string}, whose audience is {string}")]
    public Task GivenASignedInUser(string username, string audience)
    {
        _scenario.Add(username, audience);
        return _scenario.SignIn(username, TestContext.Current.CancellationToken);
    }

    [Given("the user {string}, who has never signed in, whose audience is {string}")]
    public void GivenAUserWhoNeverSignedIn(string username, string audience) => _scenario.Add(username, audience);

    [When("a platform administrator changes the audience of {string} to {string}")]
    public Task WhenChanged(string username, string audience)
        => _scenario.Change(username, audience, platformAdministrator: true, TestContext.Current.CancellationToken);

    [When("a platform administrator removes the audience of {string}")]
    public Task WhenRemoved(string username)
        => _scenario.Change(username, null, platformAdministrator: true, TestContext.Current.CancellationToken);

    [When("someone who is not a platform administrator removes the audience of {string}")]
    public Task WhenRemovedByAnotherCaller(string username)
        => _scenario.Change(username, null, platformAdministrator: false, TestContext.Current.CancellationToken);

    [Then("the change is answered {int}")]
    public void ThenTheChangeIsAnswered(int status) => _scenario.Status.ShouldBe(status);

    // Asked before any change too: a check that refused everything would pass the refusals below.
    [Given("the access token and the session of {string} are accepted")]
    [Then("the access token and the session of {string} are still accepted")]
    public async Task ThenTheyAreAccepted(string username)
        => (await _scenario.Accepted(username, TestContext.Current.CancellationToken)).ShouldBe((true, true));

    [Then("the access token and the session {string} had are refused")]
    public async Task ThenTheyAreRefused(string username)
        => (await _scenario.Accepted(username, TestContext.Current.CancellationToken)).ShouldBe((false, false));

    [Then("a new access token and a new session of {string} are accepted")]
    public async Task ThenNewOnesAreAccepted(string username)
        => (await _scenario.AcceptedAfterSigningInAgain(username, TestContext.Current.CancellationToken)).ShouldBe((true, true));
}
