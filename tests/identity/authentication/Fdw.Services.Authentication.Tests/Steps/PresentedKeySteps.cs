using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>
/// The steps of ApiKeyKinds.feature, KeyAudience.feature and KeyAuthorizationDetails.feature: what the API key handler makes of a presented key
/// (FDW-8372, FDW-8366, FDW-9652, FDW-9649).
/// </summary>
[Binding]
internal sealed class PresentedKeySteps
{
    private const string Suffix = "0123456789ABCDEFGHIJKLMNOPQRSTUV";

    // The custom claim FDW-9652 retired: no key carries it.
    private const string RetiredAudienceClaim = "audience";

    private readonly PresentedKeyScenario _scenario;

    public PresentedKeySteps(PresentedKeyScenario scenario) => _scenario = scenario;

    [Given("a user who holds the permission {string}")]
    public void GivenAUserWhoHolds(string permission) => _scenario.Permissions.Add(permission);

    [Given("the user's audience is the tenant {string}")]
    public void GivenTheAudienceIs(string tenant) => _scenario.Audience = _scenario.Tenant(tenant);

    [Given("the user has an agent key labelled {string}")]
    public void GivenAnAgentKey(string label) => _scenario.AgentLabel = label;

    // Every user of a scenario may hold a token; the step says this scenario's does.
    [Given("the user has a personal access token")]
    public void GivenAPersonalAccessToken() => _scenario.TokenFormat.ShouldNotBeNullOrEmpty();

    [Given("personal access tokens have the same format as agent keys")]
    public void GivenOneFormat() => _scenario.TokenFormat = PresentedKeyScenario.AgentKeyFormat;

    [Given("the user's keys were created with the details of the tenant {string}, and the details are stored")]
    public void GivenTheKeysStateStoredDetails(string tenant)
    {
        _scenario.StatesDetails = true;
        _scenario.StoredTenants.Add(tenant);
    }

    [Given("the user's keys were created with authorization details, and none are stored")]
    public void GivenTheKeysStateMissingDetails() => _scenario.StatesDetails = true;

    [Then("the request carries no authorization details")]
    public void ThenItCarriesNoDetails() => _scenario.Carried(ClaimDefinitions.authorization_details.Name).ShouldBeEmpty();

    [Given("the user is disabled")]
    public void GivenTheUserIsDisabled() => _scenario.UserDisabled = true;

    [Given("the tenant the user acts in is inactive")]
    public void GivenTheTenantIsInactive() => _scenario.TenantInactive = true;

    [Given("the users cannot be read")]
    public void GivenTheUsersCannotBeRead() => _scenario.UsersUnreadable = true;

    [When("a request presents the agent key")]
    public Task WhenTheAgentKeyIsPresented() => _scenario.Present(PresentedKeyScenario.AgentKeyFormat + Suffix, TestContext.Current.CancellationToken);

    [When("a request presents the personal access token")]
    public Task WhenTheTokenIsPresented() => _scenario.Present(_scenario.TokenFormat + Suffix, TestContext.Current.CancellationToken);

    [When("a request presents a key in no kind's format")]
    public Task WhenAKeyOfNoKindIsPresented() => _scenario.Present("other-" + Suffix, TestContext.Current.CancellationToken);

    [Then("the request is signed in as the user")]
    public void ThenItIsSignedInAsTheUser()
    {
        _scenario.Result.ShouldNotBeNull().Succeeded.ShouldBeTrue(_scenario.Result.Failure?.Message);
        _scenario.Carried(ClaimDefinitions.sub.Name).ShouldBe([_scenario.UserId.ToString()]);
    }

    [Then("the request carries the permission {string}")]
    public void ThenItCarriesThePermission(string permission) => _scenario.Carried(ClaimDefinitions.perm.Name).ShouldBe([permission]);

    [Then("the request says the agent {string} is driving")]
    public void ThenTheAgentIsDriving(string label)
    {
        _scenario.Carried(ClaimDefinitions.agent.Name).ShouldBe(["true"]);
        _scenario.Carried(ClaimDefinitions.agentLabel.Name).ShouldBe([label]);
        _scenario.Carried(ClaimDefinitions.agentKeyId.Name).ShouldBe(["7"]);
    }

    [Then("the request says no agent is driving")]
    public void ThenNoAgentIsDriving() => _scenario.Carried(ClaimDefinitions.agent.Name).ShouldBeEmpty();

    [Then("the request serves the tenant {string}")]
    public void ThenItServesTheTenant(string tenant)
    {
        _scenario.Carried(ClaimDefinitions.authorization_details.Name)
            .ShouldBe([$$"""{"type":"tenant","identifiers":["{{_scenario.Tenant(tenant)}}"]}"""]);
        _scenario.Served().ShouldBe(_scenario.Tenant(tenant));
        _scenario.Carried(RetiredAudienceClaim).ShouldBeEmpty();
    }

    [Then("the request serves no tenant")]
    public void ThenItServesNoTenant()
    {
        _scenario.Carried(ClaimDefinitions.authorization_details.Name).ShouldBeEmpty();
        _scenario.Served().ShouldBeNull();
        _scenario.Carried(RetiredAudienceClaim).ShouldBeEmpty();
    }

    [Then("the request still acts in the user's own tenant")]
    public void ThenItActsInItsOwnTenant() => _scenario.Carried(ClaimDefinitions.tenantId.Name).ShouldBe([_scenario.OwnTenant.ToString()]);

    [Then("the request is refused with status {int}")]
    public void ThenItIsRefused(int status)
    {
        _scenario.Result.ShouldNotBeNull().Succeeded.ShouldBeFalse();
        _scenario.Result.None.ShouldBeFalse("the API key scheme refuses the key and does not pass it on");
        _scenario.Status.ShouldBe(status);
    }

    [Then("the refusal is logged as {int}")]
    public void ThenTheRefusalIsLogged(int number) => _scenario.Logged.Numbers.ShouldContain(number);

    [Then("no kind was asked to validate the key")]
    public void ThenNoKindValidated()
    {
        _scenario.AgentKeys.Verify(s => s.ValidateKey(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _scenario.Tokens.Verify(s => s.ValidateToken(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Then("the owner was read in the system's own context")]
    public void ThenTheOwnerWasReadAsTheSystem() => _scenario.ReadAsSystem.ShouldBe(true);

    [Then("the tenant, the service's own row and the owner were each read in the system's own context")]
    public void ThenEveryReadWasMadeAsTheSystem()
    {
        _scenario.ReadsBeforeSignIn.Keys.Order(System.StringComparer.Ordinal).ShouldBe(["the owner", "the service's own row", "the tenant"]);
        _scenario.ReadsBeforeSignIn.Values.ShouldAllBe(asSystem => asSystem);
    }

    [Then("nothing was read in the system's own context")]
    public void ThenNothingWasReadAsTheSystem() => _scenario.ReadsBeforeSignIn.ShouldBeEmpty();

    [Then("no caller is left in place after the read")]
    public void ThenNoCallerIsLeft() => _scenario.CallerAfter.ShouldBeNull();
}
