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
        _scenario.Failure = Failure.From(new GenericMessage(MessageSeverity.Error, message, code));

    [Given("the failure is stated as raised by the connection {string}")]
    [When("the failure is stated as raised by the connection {string}")]
    public void TheFailureIsStatedAsRaisedByTheConnection(string connection) =>
        _scenario.Failure = ConnectionFailures.RaisedBy<int>(_scenario.Failure.ShouldNotBeNull(), Guid.Parse(connection)).WithoutValue();

    [When("the data layer wraps the failure with the sentence {string} and the code {string}")]
    public void TheDataLayerWrapsTheFailure(string sentence, string code) =>
        _scenario.Failure = ConnectionFailures.Caused<string>(_scenario.Failure.ShouldNotBeNull(), new GenericMessage(MessageSeverity.Error, sentence, code)).WithoutValue();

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

    // FDW-6064: a cancel is not a failure, so no connection is blamed for it and the data layer's sentence does not turn it into one.
    [Given("a cancel with the message {string}")]
    public void ACancelWithTheMessage(string message) =>
        _scenario.Failure = Cancelled.From(new GenericMessage(MessageSeverity.Information, message, "ABSTRACTIONS6-11009", "Test", 11009));

    [Given("a lookup that gave nothing")]
    public void ALookupThatGaveNothing() =>
        _scenario.Failure = Result.Succeeded();

    [Given("the result carries the connection id {string} as a detail")]
    public void TheResultCarriesTheConnectionIdAsADetail(string connection) =>
        _scenario.Failure = _scenario.Failure.ShouldNotBeNull().WithDetails(ResultDetails.Create(ConnectionFailures.ConnectionIdKey, Guid.Parse(connection).ToString("D")));

    [Given("the result carries the detail {string} with the value {int}")]
    public void TheResultCarriesTheDetail(string key, int value) =>
        _scenario.Failure = _scenario.Failure.ShouldNotBeNull().WithDetails(ResultDetails.Create(key, value));

    [Then("the result is a cancel")]
    public void TheResultIsACancel() =>
        _scenario.Failure.ShouldNotBeNull().IsCancelled.ShouldBeTrue();

    [Then("the result is a failure, not a cancel")]
    public void TheResultIsAFailureNotACancel()
    {
        var result = _scenario.Failure.ShouldNotBeNull();
        result.IsFailure.ShouldBeTrue();
        result.IsCancelled.ShouldBeFalse();
    }

    [Then("the result has no failure code")]
    public void TheResultHasNoFailureCode() =>
        _scenario.Failure.ShouldNotBeNull().FailureResultCode().ShouldBeNull();

    [Then("the result carries the detail {string} with the value {int}")]
    public void TheResultCarriesTheDetailWithTheValue(string key, int value) =>
        _scenario.Failure.ShouldNotBeNull().Details.ShouldNotBeNull().Data[key].ShouldBe(value);

    [Then("the failure has {int} messages")]
    public void TheFailureHasMessages(int count) =>
        _scenario.Failure.ShouldNotBeNull().Messages.Count.ShouldBe(count);
}
