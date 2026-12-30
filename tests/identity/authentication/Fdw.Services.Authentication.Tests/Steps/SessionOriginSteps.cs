using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>The steps of SessionOriginRefusal.feature: how a write from an origin the Session service lists or does not list is answered (FDW-8861).</summary>
[Binding]
internal sealed class SessionOriginSteps
{
    private readonly SessionOriginScenario _scenario;

    public SessionOriginSteps(SessionOriginScenario scenario) => _scenario = scenario;

    [Given("a Session service that lists the origin {string}")]
    public void GivenTheServiceListsTheOrigin(string origin) => _scenario.AllowedOrigins = origin;

    [Given("a browser holding a live session")]
    public void GivenABrowserHoldingALiveSession()
    {
        _scenario.HoldsCookie = true;
        _scenario.StoreHoldsSession = true;
    }

    [Given("a browser holding no session cookie")]
    public void GivenABrowserHoldingNoCookie() => _scenario.HoldsCookie = false;

    [Given("a browser holding a session the store does not hold")]
    public void GivenABrowserHoldingAnUnknownSession() => _scenario.StoreHoldsSession = false;

    [When("the browser writes from the origin {string}")]
    public Task WhenTheBrowserWritesFrom(string origin) => _scenario.Write(origin, TestContext.Current.CancellationToken);

    [When("the browser writes and sends no origin")]
    public Task WhenTheBrowserWritesSendingNoOrigin() => _scenario.Write(null, TestContext.Current.CancellationToken);

    [Then("the write is not signed in")]
    public void ThenTheWriteIsNotSignedIn() => _scenario.Result.ShouldNotBeNull().Succeeded.ShouldBeFalse();

    [Then("the write is signed in as the session's user")]
    public void ThenTheWriteIsSignedIn()
    {
        _scenario.Result.ShouldNotBeNull().Succeeded.ShouldBeTrue(_scenario.Result.Failure?.Message);
        _scenario.Result.Principal.ShouldNotBeNull().FindFirst(ClaimDefinitions.sub.Name)!.Value.ShouldBe(SessionOriginScenario.User.ToString());
    }

    [Then("the host answers it with status {int}")]
    public void ThenTheHostAnswers(int status)
    {
        _scenario.Refusal.ShouldNotBeNull("the handler recorded no refusal, so the host would challenge it as a missing sign-in");
        _scenario.Status.ShouldBe(status);
    }

    [Then("the answer's message states the origin {string} and says to add it to AllowedOrigins")]
    public void ThenTheAnswerStatesTheOrigin(string origin)
    {
        var detail = _scenario.Problem.ShouldNotBeNull().Detail.ShouldNotBeNull();
        detail.ShouldContain(origin);
        detail.ShouldContain("AllowedOrigins");
        detail.ShouldContain("Add it");
    }

    [Then("the answer's message says the write must send an Origin header")]
    public void ThenTheAnswerSaysTheWriteMustSendAnOrigin() => _scenario.Problem.ShouldNotBeNull().Detail.ShouldNotBeNull().ShouldContain("must send an Origin header");

    [Then("no refusal is recorded for the write")]
    public void ThenNoRefusalIsRecorded() => _scenario.Refusal.ShouldBeNull();
}
