using System.Linq;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Settings.Tests.Steps;

/// <summary>The steps of InMemoryJoinSetting.feature: what the join policy answers over what the server settings hold.</summary>
[Binding]
internal sealed class InMemoryJoinSettingSteps
{
    private readonly InMemoryJoinSettingScenario _scenario;

    public InMemoryJoinSettingSteps(InMemoryJoinSettingScenario scenario) => _scenario = scenario;

    [Given("the server states {string}")]
    public void GivenTheServerStates(string value) => _scenario.Settings = ServerSettingStore.Holding(ServerSettingStore.Row(value));

    [Given("the server's row states {string} and is inactive")]
    public void GivenTheServersRowIsInactive(string value) =>
        _scenario.Settings = ServerSettingStore.Holding(ServerSettingStore.Row(value, active: false));

    [Given("the server states nothing")]
    public void GivenTheServerStatesNothing() => _scenario.Settings = ServerSettingStore.Empty();

    [Given("the server's settings cannot be read")]
    public void GivenTheSettingsCannotBeRead() => _scenario.Settings = ServerSettingStore.Unreadable();

    [Given("the setting has a record and no value row")]
    public void GivenTheSettingHasNoValueRow() => _scenario.Settings = ServerSettingStore.Holding(null);

    [Given("the host declares false at registration")]
    public void GivenTheHostDeclaresFalse()
    {
        _scenario.HostDeclared = true;
        ServiceTypeDefaults.Override(InMemoryJoinOption.Instance, InMemoryJoinOption.InMemoryJoinIgnoresCase, false);
    }

    [When("a join asks whether to ignore case")]
    public async Task WhenAJoinAsks() =>
        _scenario.Answer = await new InMemoryJoinPolicy(_scenario.Settings.ShouldNotBeNull().Object, NullLogger<InMemoryJoinPolicy>.Instance)
            .IgnoresCase(TestContext.Current.CancellationToken);

    [Then("the answer is yes")]
    public void ThenTheAnswerIsYes() => Answered().ShouldBeTrue();

    [Then("the answer is no")]
    public void ThenTheAnswerIsNo() => Answered().ShouldBeFalse();

    [Then("the join is refused with {string}")]
    public void ThenTheJoinIsRefused(string code)
    {
        var answer = _scenario.Answer.ShouldNotBeNull();
        answer.IsFailure.ShouldBeTrue();
        answer.Messages.Select(message => message.Code).ShouldContain(code);
    }

    // The declared value is held for the process; a scenario that changed it states the framework's own value again. The scenarios of one
    // feature run one at a time, and this feature holds every case that depends on the value.
    [AfterScenario]
    public void PutTheDeclaredValueBack()
    {
        if (_scenario.HostDeclared)
        {
            ServiceTypeDefaults.Override(InMemoryJoinOption.Instance, InMemoryJoinOption.InMemoryJoinIgnoresCase, true);
        }
    }

    private bool Answered()
    {
        var answer = _scenario.Answer.ShouldNotBeNull();
        answer.HasSucceeded(out var answerValue).ShouldBeTrue(answer.CurrentMessage);
        return answerValue;
    }
}
