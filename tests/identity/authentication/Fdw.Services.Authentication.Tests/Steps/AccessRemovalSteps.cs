using System.Threading.Tasks;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>The steps of AccessRemovalSignIns.feature: what removing access does to the sign-ins a user already has (FDW-8406).</summary>
[Binding]
internal sealed class AccessRemovalSteps
{
    private readonly AccessRemovalScenario _scenario;

    public AccessRemovalSteps(AccessRemovalScenario scenario) => _scenario = scenario;

    [Given("the signed-in person {string}, a {string} of the organization")]
    public Task GivenAMember(string name, string role) => _scenario.Add(name, role, TestContext.Current.CancellationToken);

    [Given("the signed-in person {string}, who is not in the organization")]
    public Task GivenAPersonOutside(string name) => _scenario.Add(name, null, TestContext.Current.CancellationToken);

    [Given("the host registers no administrative audit")]
    public void GivenNoAudit() => _scenario.NoAudit = true;

    [Given("sign-ins cannot be ended")]
    public void GivenSignInsCannotBeEnded() => _scenario.SignInsCanBeEnded(false);

    [Given("sign-ins can be ended again")]
    public void GivenSignInsCanBeEndedAgain() => _scenario.SignInsCanBeEnded(true);

    [When("the user {string} is deleted")]
    public Task WhenDeleted(string name) => _scenario.DeleteUser(name, TestContext.Current.CancellationToken);

    [When("the user {string} is disabled")]
    public Task WhenDisabled(string name) => _scenario.DisableUser(name, TestContext.Current.CancellationToken);

    [When("the password login of {string} is removed")]
    public Task WhenPasswordRemoved(string name) => _scenario.RemovePassword(name, TestContext.Current.CancellationToken);

    [When("an external identity of {string} is removed")]
    public Task WhenIdentityRemoved(string name) => _scenario.UnbindIdentity(name, TestContext.Current.CancellationToken);

    [Then("the user {string} is still there")]
    public void ThenTheUserIsThere(string name) => _scenario.IsThere(name).ShouldBeTrue();

    [When("the tenant of {string} is deactivated")]
    public Task WhenTenantDeactivated(string name) => _scenario.DeactivateTenant(name, TestContext.Current.CancellationToken);

    [When("the tenant of {string} is deleted")]
    public Task WhenTenantDeleted(string name) => _scenario.DeleteTenant(name, TestContext.Current.CancellationToken);

    [When("the organization is deactivated")]
    public Task WhenOrganizationDeactivated() => _scenario.DeactivateOrganization(TestContext.Current.CancellationToken);

    [When("{string} is removed from the organization")]
    public Task WhenRemoved(string name) => _scenario.RemoveMember(name, TestContext.Current.CancellationToken);

    [When("{string} is given the role {string} in the organization")]
    public Task WhenGiven(string name, string role) => _scenario.GiveRole(name, role, TestContext.Current.CancellationToken);

    [When("the permissions of the organization role {string} are changed")]
    public Task WhenTheRoleChanges(string role) => _scenario.ChangeRole(role, TestContext.Current.CancellationToken);

    [Then("the request is answered {int}")]
    public void ThenTheRequestIsAnswered(int status) => _scenario.Status.ShouldBe(status);

    [Then("the sign-ins of {string} are still accepted")]
    public async Task ThenTheyAreAccepted(string name)
        => (await _scenario.Accepted(name, TestContext.Current.CancellationToken)).ShouldBe((true, true));

    [Then("the sign-ins {string} had are refused")]
    public async Task ThenTheyAreRefused(string name)
        => (await _scenario.Accepted(name, TestContext.Current.CancellationToken)).ShouldBe((false, false));

    [Then("new sign-ins of {string} are accepted")]
    public async Task ThenNewOnesAreAccepted(string name)
        => (await _scenario.AcceptedAfterSigningInAgain(name, TestContext.Current.CancellationToken)).ShouldBe((true, true));
}
