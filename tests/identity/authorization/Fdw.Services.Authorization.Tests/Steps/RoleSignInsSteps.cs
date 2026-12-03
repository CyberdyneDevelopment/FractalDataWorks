using System.Threading.Tasks;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authorization.Tests.Steps;

/// <summary>The steps of RoleSignIns.feature: the role routes that end sign-ins, when that or the audit record fails (FDW-8504).</summary>
[Binding]
internal sealed class RoleSignInsSteps
{
    private readonly RoleSignInsScenario _scenario;

    public RoleSignInsSteps(RoleSignInsScenario scenario) => _scenario = scenario;

    [Given("the role {string}, held by {string} and {string}")]
    public void GivenARoleHeld(string role, string first, string second) => _scenario.Hold(role, first, second);

    [Given("{string}, who holds no role")]
    public void GivenAUserWithoutARole(string username) => _scenario.Add(username);

    [Given("sign-ins cannot be ended")]
    public void GivenSignInsCannotBeEnded() => _scenario.SignInsUnendable = true;

    [Given("sign-ins cannot be ended once the role is deleted")]
    public void GivenSignInsCannotBeEndedOnceDeleted() => _scenario.UnendableOnceDeleted = true;

    [Given("sign-ins can be ended again")]
    public void GivenSignInsCanBeEndedAgain() => _scenario.SignInsUnendable = false;

    [Given("the role {string} is shared by every tenant")]
    public void GivenTheRoleIsShared(string role)
    {
        role.ShouldNotBeNullOrEmpty();
        _scenario.Shared = true;
    }

    [Given("the caller administers one tenant")]
    public void GivenATenantAdministrator() => _scenario.PlatformAdministrator = false;

    [Given("the caller is a platform administrator")]
    public void GivenAPlatformAdministrator() => _scenario.PlatformAdministrator = true;

    [Given("the caller acts in another tenant")]
    public void GivenTheCallerActsInAnotherTenant() => _scenario.ActsInAnotherTenant = true;

    [Given("the store refuses to delete the role")]
    public void GivenTheStoreRefusesTheDelete() => _scenario.DeleteRefused = true;

    [Given("role changes cannot be recorded")]
    public void GivenRoleChangesCannotBeRecorded() => _scenario.Unrecordable = true;

    [Given("the role {string} is revoked from {string}")]
    [When("the role {string} is revoked from {string}")]
    public Task WhenRevoked(string role, string username) => _scenario.Revoke(role, username, TestContext.Current.CancellationToken);

    [Given("the permissions of {string} are replaced")]
    [When("the permissions of {string} are replaced")]
    public Task WhenPermissionsAreReplaced(string role) => _scenario.ReplacePermissions(role, TestContext.Current.CancellationToken);

    [Given("the role {string} is deleted")]
    [When("the role {string} is deleted")]
    public Task WhenDeleted(string role) => _scenario.Delete(role, TestContext.Current.CancellationToken);

    [Then("the role answer is {int}")]
    public void ThenTheAnswerIs(int status) => _scenario.Status.ShouldBe(status);

    [Then("the role answer is {int} with code {string}")]
    public void ThenTheAnswerIsWithCode(int status, string code)
    {
        _scenario.Status.ShouldBe(status);
        _scenario.AnswerCode.ShouldBe(code);
    }

    [Then("the role answer says {string}")]
    public void ThenTheAnswerSays(string text) => _scenario.AnswerDetail.ShouldBe(text);

    [Then("{string} no longer holds the role")]
    public void ThenTheRoleIsNotHeld(string username) => _scenario.Holds(username).ShouldBeFalse();

    [Then("the role change {string} is recorded")]
    public void ThenTheChangeIsRecorded(string kind) => _scenario.Recorded.ShouldBe([kind]);

    [Then("no sign-in was ended")]
    public void ThenNoSignInWasEnded() => _scenario.Ended.ShouldBeEmpty();

    [Then("no role change is recorded")]
    public void ThenNothingIsRecorded() => _scenario.Recorded.ShouldBeEmpty();

    [Then("the sign-ins of {string} are ended")]
    public void ThenSignInsAreEnded(string username) => _scenario.Ended.ShouldContain(_scenario.User(username));

    [Then("the role {string} still exists")]
    public void ThenTheRoleExists(string role)
    {
        role.ShouldNotBeNullOrEmpty();
        _scenario.RoleExists.ShouldBeTrue();
    }

    [Then("the role {string} no longer exists")]
    public void ThenTheRoleIsGone(string role)
    {
        role.ShouldNotBeNullOrEmpty();
        _scenario.RoleExists.ShouldBeFalse();
    }
}
