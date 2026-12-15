using Fdw.Messages;
using Fdw.Results;
using Reqnroll;

namespace Fdw.Services.Data.Abstractions.Tests.Steps;

/// <summary>The steps of ConnectionFailures.feature: a failure that names the connection that raised it.</summary>
[Binding]
internal sealed class ConnectionFailureSteps
{
    private readonly AbstractionsScenario _scenario;

    public ConnectionFailureSteps(AbstractionsScenario scenario) => _scenario = scenario;

    [Given("a failure with the message {string} and the code {string}")]
    public void AFailureWithTheMessageAndTheCode(string message, string code) =>
        _scenario.Failure = GenericResult.Failure(new GenericMessage(MessageSeverity.Error, message, code));

    [Given("the failure is stated as raised by the connection {string}")]
    [When("the failure is stated as raised by the connection {string}")]
    public void TheFailureIsStatedAsRaisedByTheConnection(string connection) =>
        _scenario.Failure = ConnectionFailures.RaisedBy<int>(_scenario.Failure.ShouldNotBeNull(), Guid.Parse(connection));

    [When("the data layer wraps the failure with the sentence {string} and the code {string}")]
    public void TheDataLayerWrapsTheFailure(string sentence, string code) =>
        _scenario.Failure = ConnectionFailures.Caused<string>(_scenario.Failure.ShouldNotBeNull(), new GenericMessage(MessageSeverity.Error, sentence, code));

    [Then("the failure names the connection {string}")]
    public void TheFailureNamesTheConnection(string connection) =>
        ConnectionFailures.ConnectionOf(_scenario.Failure.ShouldNotBeNull()).ShouldBe(Guid.Parse(connection));

    [Then("the failure names no connection")]
    public void TheFailureNamesNoConnection() =>
        ConnectionFailures.ConnectionOf(_scenario.Failure.ShouldNotBeNull()).ShouldBeNull();

    [Then("the first message of the failure has the code {string}")]
    public void TheFirstMessageOfTheFailureHasTheCode(string code) =>
        _scenario.Failure.ShouldNotBeNull().Messages[0].Code.ShouldBe(code);

    [Then("the current message of the failure is {string}")]
    public void TheCurrentMessageOfTheFailureIs(string text) =>
        _scenario.Failure.ShouldNotBeNull().CurrentMessage.ShouldBe(text);
}
