using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Users.Endpoints;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Users.Tests.Steps;

/// <summary>
/// The steps of ApiKeyRoutes.feature: the key routes over the kinds of API key the host holds (FDW-8372), and the authorization details a key is
/// created with (FDW-9649).
/// </summary>
[Binding]
internal sealed class ApiKeyRoutesSteps
{
    private readonly ApiKeyRoutesScenario _scenario;

    public ApiKeyRoutesSteps(ApiKeyRoutesScenario scenario) => _scenario = scenario;

    // The kinds register themselves from Fdw.Services.Authentication. Without both, every scenario here would run on no kinds, so this fails first.
    [Given("the host holds the key kinds {string} and {string}")]
    public static void GivenTheKinds(string first, string second)
    {
        ReferenceEquals(ApiKeyKinds.ByNameInAnyCase(first), ApiKeyKinds.NotFound).ShouldBeFalse(first);
        ReferenceEquals(ApiKeyKinds.ByNameInAnyCase(second), ApiKeyKinds.NotFound).ShouldBeFalse(second);
    }

    [Given("the account {string} holds the agent key {string} and the token {string}")]
    public void GivenTheAccount(string username, string agentKey, string token)
    {
        _scenario.Username = username;
        _scenario.AgentKey = agentKey;
        _scenario.Token = token;
    }

    // The scenario's only account is its caller.
    [Given("{string} is signed in")]
    public void GivenSignedIn(string username) => _scenario.Username.ShouldBe(username);

    [Given("the agent keys cannot be read")]
    public void GivenTheAgentKeysCannotBeRead() => _scenario.AgentKeysUnreadable = true;

    [Given("the user tokens cannot be read")]
    public void GivenTheTokensCannotBeRead() => _scenario.TokensUnreadable = true;

    [When("{string} lists the keys")]
    public Task WhenListed(string username) => As(username).List(TestContext.Current.CancellationToken);

    [When("{string} mints a key of the kind {string}")]
    public Task WhenMinted(string username, string kind) => As(username).Mint(kind, TestContext.Current.CancellationToken);

    [When("{string} revokes a key of the kind {string}")]
    public Task WhenRevoked(string username, string kind) => As(username).Revoke(kind, TestContext.Current.CancellationToken);

    [Then("the key route answers {int}")]
    public void ThenItAnswers(int status) => _scenario.Status.ShouldBe(status, _scenario.Body);

    [Then("the key route answers a failure")]
    public void ThenItAnswersAFailure() => _scenario.Status.ShouldBeGreaterThanOrEqualTo(400, _scenario.Body);

    [Then("the list holds the {string} key {string} and the {string} key {string}")]
    public void ThenTheListHolds(string firstKind, string first, string secondKind, string second)
        => _scenario.Listed.ShouldNotBeNull().Select(key => (key.Kind, key.Label)).ToArray()
            .ShouldBe([(firstKind, first), (secondKind, second)], ignoreOrder: true);

    [Then("the answer holds no key")]
    public void ThenNoKeyIsAnswered()
    {
        _scenario.Body.ShouldNotContain(_scenario.AgentKey);
        _scenario.Body.ShouldNotContain(_scenario.Token);
    }

    [Then("the answer lists the kinds {string}")]
    public void ThenTheKindsAreListed(string kinds) => _scenario.Body.ShouldContain(kinds);

    [Then("an {string} key was minted")]
    public void ThenAKeyWasMinted(string kind)
    {
        kind.ShouldBe("agent");
        _scenario.AgentKeys.Verify(Minting(), Times.Once);
        NoTokenMinted();
    }

    [Then("no key was minted")]
    public void ThenNoKeyWasMinted()
    {
        _scenario.AgentKeys.Verify(Minting(), Times.Never);
        NoTokenMinted();
    }

    [Then("no key was revoked")]
    public void ThenNoKeyWasRevoked()
    {
        _scenario.AgentKeys.Verify(s => s.DeleteKey(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        _scenario.Tokens.Verify(s => s.RevokeToken(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Given("{string} carries the authorization detail of the tenant {string}")]
    public void GivenTheCallerCarries(string username, string tenant)
    {
        _scenario.Username.ShouldBe(username);
        _scenario.HeldTenants.Add(tenant);
    }

    [Given("the details of the keys cannot be stored")]
    public void GivenTheDetailsCannotBeStored() => _scenario.DetailsUnwritable = true;

    [Given("the agent key was given the details of the tenant {string}")]
    public void GivenTheAgentKeyWasGiven(string tenant) => _scenario.AgentKeyGiven(tenant);

    [When("{string} mints an {string} key with the details of the tenant {string}")]
    public Task WhenMintedWithTheTenant(string username, string kind, string tenant)
        => As(username).Mint(kind, $$"""[{"type":"tenant","identifiers":["{{_scenario.TenantId(tenant):D}}"]}]""", TestContext.Current.CancellationToken);

    [When("{string} mints an {string} key with the details {string}")]
    public Task WhenMintedWithTheDetails(string username, string kind, string details)
        => As(username).Mint(kind, details, TestContext.Current.CancellationToken);

    [Then("the details of the tenant {string} were stored for the minted key")]
    public void ThenTheDetailsWereStored(string tenant)
        => _scenario.StoredDetails[_scenario.MintedKeyId].ShouldHaveSingleItem().Identifiers.ShouldBe([_scenario.TenantId(tenant).ToString("D")]);

    [Then("the minted key states authorization details on its row")]
    public void ThenTheKeyStatesDetails()
        => _scenario.AgentKeys.Verify(
            s => s.CreateKey(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime?>(), true, It.IsAny<CancellationToken>()), Times.Once);

    [Then("the minted key states no authorization details on its row")]
    public void ThenTheKeyStatesNoDetails()
        => _scenario.AgentKeys.Verify(
            s => s.CreateKey(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime?>(), false, It.IsAny<CancellationToken>()), Times.Once);

    [Then("no details were stored")]
    public void ThenNoDetailsWereStored() => _scenario.StoredDetails.ShouldBeEmpty();

    [Then("the answer carries the details of the tenant {string}")]
    public void ThenTheAnswerCarries(string tenant)
        => Identifiers(_scenario.Issued.ShouldNotBeNull().AuthorizationDetails).ShouldBe([_scenario.TenantId(tenant).ToString("D")]);

    [Then("the answer carries no details")]
    public void ThenTheAnswerCarriesNone()
        => _scenario.Issued.ShouldNotBeNull().AuthorizationDetails.GetArrayLength().ShouldBe(0);

    [Then("the key route's answer contains {string}")]
    public void ThenTheAnswerSays(string says) => _scenario.Body.ShouldContain(says);

    [Then("the minted key was revoked")]
    public void ThenTheMintedKeyWasRevoked()
    {
        _scenario.AgentKeys.Verify(Minting(), Times.Once);
        _scenario.AgentKeys.Verify(s => s.DeleteKey(It.IsAny<Guid>(), _scenario.MintedKeyId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Then("the {string} key {string} carries the details of the tenant {string}")]
    public void ThenTheKeyCarries(string kind, string label, string tenant)
        => Identifiers(Listed(kind, label).AuthorizationDetails).ShouldBe([_scenario.TenantId(tenant).ToString("D")]);

    [Then("the {string} key {string} carries no details")]
    public void ThenTheKeyCarriesNone(string kind, string label)
        => Listed(kind, label).AuthorizationDetails.GetArrayLength().ShouldBe(0);

    // The identifiers of the one tenant detail an answer carries, as the RFC 9396 array the route answers.
    private static List<string> Identifiers(JsonElement details)
    {
        var detail = details.EnumerateArray().ShouldHaveSingleItem();
        detail.GetProperty("type").GetString().ShouldBe("tenant");
        return [.. detail.GetProperty("identifiers").EnumerateArray().Select(id => id.GetString()!)];
    }

    private ApiKeyState Listed(string kind, string label)
        => _scenario.Listed.ShouldNotBeNull().Single(key => string.Equals(key.Kind, kind, StringComparison.Ordinal) && string.Equals(key.Label, label, StringComparison.Ordinal));

    private static System.Linq.Expressions.Expression<Action<IAgentKeyService>> Minting()
        => s => s.CreateKey(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>());

    private void NoTokenMinted()
        => _scenario.Tokens.Verify(
            s => s.CreateToken(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);

    private ApiKeyRoutesScenario As(string username)
    {
        _scenario.Username.ShouldBe(username);
        return _scenario;
    }
}
