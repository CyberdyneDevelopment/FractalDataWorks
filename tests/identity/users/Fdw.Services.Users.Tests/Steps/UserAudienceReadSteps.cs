using System;
using System.Text.Json;
using System.Threading.Tasks;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Users.Tests.Steps;

/// <summary>The steps of UserAudienceRead.feature: reading the tenant a user serves from the single read and the list (FDW-8531).</summary>
[Binding]
internal sealed class UserAudienceReadSteps
{
    private readonly UserAudienceScenario _scenario;

    public UserAudienceReadSteps(UserAudienceScenario scenario) => _scenario = scenario;

    [Given("an older copy of {string} with no audience is held in a cache")]
    public void GivenAnOlderCopy(string username)
    {
        _scenario.Username.ShouldBe(username);
        _scenario.OlderCopyCached = true;
    }

    [Given("the account of {string} cannot be read because the caller may not read it")]
    public void GivenTheAccountIsForbidden(string username)
    {
        _scenario.Username.ShouldBe(username);
        _scenario.AccountForbidden = true;
    }

    [Given("{string} is removed before the account is read")]
    public void GivenTheUserIsRemoved(string username)
    {
        _scenario.Username.ShouldBe(username);
        _scenario.RemovedBeforeAccountRead = true;
    }

    [When("the user {string} is read")]
    public Task WhenRead(string username) => _scenario.Read(username, TestContext.Current.CancellationToken);

    [When("the row of {string} is listed")]
    public Task WhenListed(string username) => _scenario.List(username, TestContext.Current.CancellationToken);

    [Then("the answer states the audience {string}")]
    public void ThenTheAnswerStates(string tenant) => AnsweredTenant().GetGuid().ShouldBe(_scenario.Tenant(tenant));

    [Then("the answer states that the user serves no tenant")]
    public void ThenTheAnswerStatesNoTenant() => AnsweredTenant().ValueKind.ShouldBe(JsonValueKind.Null);

    [Then("no user is answered")]
    public void ThenNoUserIsAnswered() => _scenario.AnswerBody.ShouldNotContain("\"username\"", Case.Insensitive);

    [Then("the listed row states nothing about an audience")]
    public void ThenTheRowStatesNothing() => _scenario.ListedRow.ShouldNotBeNull().Audience.ShouldBeNull();

    [Then("the account of the user was not read")]
    public void ThenTheAccountWasNotRead() => _scenario.AccountReads.ShouldBe(0);

    // Read from the body as it was sent: the member a client reads is what is asserted. The test host's serializer may write a member in either case, so a member is found ignoring case; when one
    // is not there the failure prints the body, so the next run shows what was sent.
    private JsonElement AnsweredTenant()
    {
        using var body = JsonDocument.Parse(_scenario.AnswerBody);
        var audience = Member(body.RootElement, "audience");
        return Member(audience, "tenantId").Clone();
    }

    private JsonElement Member(JsonElement from, string name)
    {
        if (from.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in from.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                    return property.Value;
            }
        }

        throw new InvalidOperationException($"The answer has no member '{name}'. The body sent was: {_scenario.AnswerBody}");
    }
}
