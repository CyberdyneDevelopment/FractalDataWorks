using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Results;
using Fdw.Services.Authentication.Abstractions.Steps;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>The steps of SignInOvertaken.feature: sign-ins, delegation tokens and role sessions overtaken by an access change (FDW-8503).</summary>
[Binding]
internal sealed class OvertakenSignInSteps
{
    private readonly OvertakenSignInScenario _scenario;

    public OvertakenSignInSteps(OvertakenSignInScenario scenario) => _scenario = scenario;

    [Given("the user {string} with the access {string}")]
    public void GivenAUser(string username, string access) => _scenario.Add(username, access);

    [Given("the flow waits after the access is read")]
    public void GivenTheFlowWaits() => _scenario.WaitsAfterTheRead = true;

    [Given("the flow sends the user to an external provider first")]
    public void GivenAnExternalProvider() => _scenario.ExternalProviderFirst = true;

    [Given("the check after issue is switched off")]
    public void GivenTheCheckIsOff() => _scenario.SwitchTheCheckOff();

    [Given("the ended sign-ins cannot be read")]
    public void GivenEndingsCannotBeRead() => _scenario.EndingsUnreadable = true;

    [Given("the access of {string} is changed while the sign-in reads it")]
    public void GivenAChangeWhileRead(string username) => _scenario.ChangeWhileRead(username, slowly: false);

    [Given("the access of {string} is changed while the sign-in reads it, and the cut-off is written slowly")]
    public void GivenASlowChangeWhileRead(string username) => _scenario.ChangeWhileRead(username, slowly: true);

    [Given("a suspended sign-in of {string} stored without the moment its access was read")]
    public Task GivenAnOldSuspendedSignIn(string username)
        => _scenario.StoreWithoutTheReadMoment(username, TestContext.Current.CancellationToken);

    [Given("{string} signs in for a token")]
    [When("{string} signs in for a token")]
    public Task WhenSigningInForAToken(string username) => _scenario.SignIn(username, session: false, TestContext.Current.CancellationToken);

    [Given("{string} signs in for a session")]
    [When("{string} signs in for a session")]
    public Task WhenSigningInForASession(string username) => _scenario.SignIn(username, session: true, TestContext.Current.CancellationToken);

    [Given("the access of {string} is changed")]
    [When("the access of {string} is changed")]
    public Task WhenChanged(string username) => _scenario.Change(username, TestContext.Current.CancellationToken);

    [When("the sign-in is resumed")]
    public Task WhenResumed() => _scenario.Resume(TestContext.Current.CancellationToken);

    [When("the cut-off has been written")]
    public Task WhenTheCutOffIsWritten() => _scenario.FinishWritingTheCutOff();

    [Given("a request with the session has been accepted")]
    public Task GivenAnAcceptedRequest() => _scenario.AcceptARequest(TestContext.Current.CancellationToken);

    [When("the request calls another host")]
    public Task WhenCallingAnotherHost() => _scenario.CallAnotherHost(TestContext.Current.CancellationToken);

    [When("the request starts to act with the role {string}")]
    public Task WhenActing(string role) => _scenario.ActWith(role, TestContext.Current.CancellationToken);

    [Then("the sign-in is refused as overtaken")]
    public void ThenOvertaken() => ShouldBeOvertaken(_scenario.Outcome.ShouldNotBeNull().WithoutValue());

    [Then("no sign-in is recorded")]
    public void ThenNoSignInIsRecorded() => _scenario.SignInsRecorded.ShouldBe(0);

    [Then("the sign-in succeeds with the access {string}")]
    public void ThenItSucceeds(string access)
    {
        var outcome = _scenario.Outcome.ShouldNotBeNull();
        outcome.HasSucceeded(out var outcomeValue).ShouldBeTrue(outcome.CurrentMessage);
        outcomeValue.ShouldBeOfType<FlowResult.Completed>();
        _scenario.TokenAccess().ShouldBe([access]);
    }

    [Then("the token is accepted")]
    public async Task ThenTheTokenIsAccepted() => (await _scenario.TokenIsAccepted()).ShouldBeTrue();

    [Then("the token is refused")]
    public async Task ThenTheTokenIsRefused() => (await _scenario.TokenIsAccepted()).ShouldBeFalse();

    [Then("the session is refused")]
    public async Task ThenTheSessionIsRefused() => (await _scenario.SessionIsAccepted(TestContext.Current.CancellationToken)).ShouldBeFalse();

    [Then("the sign-in fails as the host's fault, keeping the store's code {string}")]
    public void ThenTheHostsFault(string code)
    {
        var outcome = _scenario.Outcome.ShouldNotBeNull();
        outcome.IsSuccess.ShouldBeFalse();
        outcome.CodeChain.ShouldContain(AuthenticationResultCodes.ByName("IssuanceFailed"));
        Messages(outcome.WithoutValue()).ShouldContain(message => string.Equals(message.Code, code, StringComparison.Ordinal));
    }

    [Then("the sign-in is refused because the moment its access was read is not recorded")]
    public void ThenNotRecorded()
    {
        var outcome = _scenario.Outcome.ShouldNotBeNull();
        ShouldBeOvertaken(outcome.WithoutValue());
        Messages(outcome.WithoutValue()).ShouldContain(message => string.Equals(message.Code, "AUTHENTICATION-41007", StringComparison.Ordinal));
    }

    [Then("a token is forwarded")]
    public void ThenATokenIsForwarded()
    {
        var forwarded = _scenario.Forwarded.ShouldNotBeNull();
        forwarded.HasSucceeded(out var token).ShouldBeTrue(forwarded.CurrentMessage);
        token.ShouldNotBeNullOrEmpty();
    }

    [Then("no token is forwarded, because the sign-in was overtaken")]
    public void ThenNoTokenIsForwarded() => ShouldBeOvertaken(_scenario.Forwarded.ShouldNotBeNull().WithoutValue());

    [Then("the role session is started")]
    public void ThenTheRoleSessionStarts()
    {
        var acted = _scenario.Acted.ShouldNotBeNull();
        acted.IsSuccess.ShouldBeTrue(acted.CurrentMessage);
        _scenario.CookiesSet.ShouldBe(1);
    }

    [Then("the role session is refused as overtaken")]
    public void ThenTheRoleSessionIsOvertaken() => ShouldBeOvertaken(_scenario.Acted.ShouldNotBeNull());

    [Then("no cookie is set")]
    public void ThenNoCookieIsSet() => _scenario.CookiesSet.ShouldBe(0);

    private static void ShouldBeOvertaken(Result outcome)
    {
        outcome.IsSuccess.ShouldBeFalse();
        outcome.CodeChain.ShouldContain(AuthenticationResultCodes.ByName("SignInOvertaken"));
    }

    // Every message of the failure and of each failure it wraps.
    private static IEnumerable<IGenericMessage> Messages(Result result)
    {
        if (result is not Failure failure)
            yield break;

        for (Unsuccessful? link = failure; link.HasValue; link = link.GetValueOrDefault().Cause)
        {
            foreach (var message in link.GetValueOrDefault().Messages)
                yield return message;
        }
    }
}
