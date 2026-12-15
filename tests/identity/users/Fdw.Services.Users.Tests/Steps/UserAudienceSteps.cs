using System;
using System.Threading.Tasks;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Users.Tests.Steps;

/// <summary>The steps of UserAudience.feature: setting and clearing the tenant a user serves through the two endpoints (FDW-8366).</summary>
[Binding]
internal sealed class UserAudienceSteps
{
    private readonly UserAudienceScenario _scenario;

    public UserAudienceSteps(UserAudienceScenario scenario) => _scenario = scenario;

    [Given("the platform holds the tenant {string}")]
    public void GivenThePlatformHolds(string tenant) => _scenario.Hold(tenant);

    [Given("the user {string} with no audience")]
    public void GivenAUser(string username) => _scenario.Add(username);

    [Given("the audience of {string} is {string}")]
    public void GivenTheAudienceIs(string username, string tenant)
    {
        _scenario.Username.ShouldBe(username);
        _scenario.Stored = _scenario.Tenant(tenant);
    }

    [Given("the caller is a platform administrator")]
    public void GivenAPlatformAdministrator() => _scenario.PlatformAdministrator = true;

    [Given("the caller administers the tenant of {string}")]
    public void GivenATenantAdministrator(string username)
    {
        _scenario.Username.ShouldBe(username);
        _scenario.Home = Guid.CreateVersion7();
        _scenario.ActingIn = _scenario.Home;
        _scenario.HoldsAdminRole = true;
    }

    [Given("the users cannot be written")]
    public void GivenTheUsersCannotBeWritten() => _scenario.UsersUnwritable = true;

    [Given("changes cannot be recorded")]
    public void GivenChangesCannotBeRecorded() => _scenario.Unrecordable = true;

    [Given("sign-ins cannot be ended")]
    public void GivenSignInsCannotBeEnded() => _scenario.SignInsUnendable = true;

    [Given("sign-ins can be ended again")]
    public void GivenSignInsCanBeEndedAgain() => _scenario.SignInsUnendable = false;

    [Given("changes can be recorded again")]
    public void GivenChangesCanBeRecordedAgain() => _scenario.Unrecordable = false;

    [Given("the caller sets the audience of {string} to {string}")]
    [When("the caller sets the audience of {string} to {string}")]
    public Task WhenSet(string username, string tenant)
        => _scenario.Set(username, _scenario.Tenant(tenant), TestContext.Current.CancellationToken);

    [When("the caller sets the audience of {string} to a tenant the platform does not hold")]
    public Task WhenSetToAnUnknownTenant(string username)
        => _scenario.Set(username, Guid.CreateVersion7(), TestContext.Current.CancellationToken);

    [When("the caller sets the audience of {string} to no tenant")]
    public Task WhenSetToNoTenant(string username) => _scenario.Set(username, null, TestContext.Current.CancellationToken);

    [When("the caller sets the audience of {string} to the empty id")]
    public Task WhenSetToTheEmptyId(string username) => _scenario.Set(username, Guid.Empty, TestContext.Current.CancellationToken);

    [Given("the caller clears the audience of {string}")]
    [When("the caller clears the audience of {string}")]
    public Task WhenCleared(string username) => _scenario.Clear(username, TestContext.Current.CancellationToken);

    [Then("the answer is {int}")]
    public void ThenTheAnswerIs(int status) => _scenario.Status.ShouldBe(status);

    [Then("the answer is a failure")]
    public void ThenTheAnswerIsAFailure() => _scenario.Status.ShouldBeGreaterThanOrEqualTo(400);

    [Then("the answer's code is {string}")]
    public void ThenTheAnswersCodeIs(string code) => _scenario.AnswerCode.ShouldBe(code);

    [Then("the audience answer is {string}")]
    public void ThenTheAnswerSays(string text) => _scenario.AnswerDetail.ShouldBe(text);

    [Then("the stored audience of {string} is {string}")]
    public void ThenTheStoredAudienceIs(string username, string tenant)
    {
        _scenario.Username.ShouldBe(username);
        _scenario.Stored.ShouldBe(_scenario.Tenant(tenant));
    }

    [Then("{string} has no stored audience")]
    public void ThenThereIsNoStoredAudience(string username)
    {
        _scenario.Username.ShouldBe(username);
        _scenario.Stored.ShouldBeNull();
    }

    [Then("the change is recorded from no audience to {string}")]
    public void ThenSettingIsRecorded(string tenant) => ThenRecorded("UserAudienceSet", null, _scenario.Tenant(tenant).ToString());

    [Then("the change is recorded from {string} to no audience")]
    public void ThenClearingIsRecorded(string tenant) => ThenRecorded("UserAudienceCleared", _scenario.Tenant(tenant).ToString(), null);

    [Then("the change is recorded from {string} to {string}")]
    public void ThenReplacingIsRecorded(string before, string after)
        => ThenRecorded("UserAudienceSet", _scenario.Tenant(before).ToString(), _scenario.Tenant(after).ToString());

    [Then("nothing was stored or recorded")]
    public void ThenNothingWasStoredOrRecorded()
    {
        _scenario.Stores.ShouldBe(0);
        _scenario.Recorded.ShouldBeEmpty();
    }

    [Then("nothing was recorded")]
    public void ThenNothingWasRecorded() => _scenario.Recorded.ShouldBeEmpty();

    // The cut-off is taken after the store: one taken before it would leave a sign-in made in between with the old audience.
    [Then("the sign-ins {string} had are ended after the change is stored")]
    public void ThenSignInsAreEnded(string username)
    {
        _scenario.Username.ShouldBe(username);
        var (userId, cutOff) = _scenario.Ended.ShouldHaveSingleItem();
        userId.ShouldBe(_scenario.UserId);
        cutOff.ShouldBeGreaterThanOrEqualTo(_scenario.StoredAt.ShouldNotBeNull());
    }

    [Then("no sign-in was ended")]
    public void ThenNoSignInWasEnded() => _scenario.Ended.ShouldBeEmpty();

    private void ThenRecorded(string kind, string? before, string? after)
    {
        var entry = _scenario.Recorded.ShouldHaveSingleItem();
        entry.ChangeKind.ShouldBe(kind);
        entry.ItemId.ShouldBe(_scenario.UserId.ToString());
        entry.OldValue.ShouldBe(before);
        entry.NewValue.ShouldBe(after);
    }
}
