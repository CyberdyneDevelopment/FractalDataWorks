using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Authentication.Abstractions.Methods;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Users.Tests.Steps;

/// <summary>The steps of ApiKeyRoutes.feature: the key routes over the kinds of API key the host holds (FDW-8372).</summary>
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

    private static System.Linq.Expressions.Expression<Action<IAgentKeyService>> Minting()
        => s => s.CreateKey(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>());

    private void NoTokenMinted()
        => _scenario.Tokens.Verify(
            s => s.CreateToken(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Never);

    private ApiKeyRoutesScenario As(string username)
    {
        _scenario.Username.ShouldBe(username);
        return _scenario;
    }
}
