using Reqnroll;

namespace Fdw.Services.Execution.Abstractions.Tests.Steps;

/// <summary>The steps every message feature shares: what the message that was raised says and carries.</summary>
[Binding]
internal sealed class MessageSteps
{
    private readonly MessageScenario _scenario;

    public MessageSteps(MessageScenario scenario) => _scenario = scenario;

    [Then("the message text is {string}")]
    public void TheMessageTextIs(string text) => _scenario.Message.ShouldNotBeNull().Message.ShouldBe(text);

    [Then("the message has the id {int} and the name {string}")]
    public void TheMessageHasTheIdAndTheName(int id, string name)
    {
        var message = _scenario.Message.ShouldNotBeNull();

        message.Id.ShouldBe(id);
        message.Name.ShouldBe(name);
    }

    [Then("the message has the severity {string} and the code {string}")]
    public void TheMessageHasTheSeverityAndTheCode(string severity, string code)
    {
        var message = _scenario.Message.ShouldNotBeNull();

        message.Severity.ToString().ShouldBe(severity);
        message.Code.ShouldBe(code);
    }

    [Then("the message originates in {string}")]
    public void TheMessageOriginatesIn(string origin) => _scenario.Message.ShouldNotBeNull().OriginatedIn.ShouldBe(origin);
}
