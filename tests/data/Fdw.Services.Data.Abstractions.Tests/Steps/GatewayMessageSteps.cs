using System.Globalization;
using Fdw.Messages;
using Fdw.Services.Data.Abstractions.Messages;
using Reqnroll;

namespace Fdw.Services.Data.Abstractions.Tests.Steps;

/// <summary>The steps of DataGatewayMessages.feature.</summary>
[Binding]
internal sealed class GatewayMessageSteps
{
    // The two public identifiers a message states, read by the word a row of the Examples uses for it.
    private static readonly Dictionary<string, Func<DataGatewayMessage, string?>> Properties = new(StringComparer.Ordinal)
    {
        ["id"] = message => message.Id.ToString(CultureInfo.InvariantCulture),
        ["code"] = message => message.Code,
    };

    private readonly AbstractionsScenario _scenario;

    public GatewayMessageSteps(AbstractionsScenario scenario) => _scenario = scenario;

    [When("the message that a connection was not found is raised")]
    public void TheMessageThatAConnectionWasNotFoundIsRaised() => _scenario.Message = new ConnectionNotFoundMessage();

    [When("the message that retrieving a connection failed is raised")]
    public void TheMessageThatRetrievingAConnectionFailedIsRaised() => _scenario.Message = new ConnectionRetrievalFailedMessage();

    [When("the message that a container was not found in configuration is raised")]
    public void TheMessageThatAContainerWasNotFoundIsRaised() => _scenario.Message = new ContainerNotFoundMessage();

    [When("a data gateway message is raised with the id {int}, the name {string}, the severity {string} and the text {string}, and no code is given")]
    public void ADataGatewayMessageIsRaisedWithNoCode(int id, string name, string severity, string text) =>
        _scenario.Message = new TestableGatewayMessage(id, name, Enum.Parse<MessageSeverity>(severity), text);

    [Then("the message has the {word} {string}")]
    public void TheMessageHasThe(string property, string value) =>
        Properties[property](_scenario.Message.ShouldNotBeNull()).ShouldBe(value);

    [Then("the message has no code")]
    public void TheMessageHasNoCode() => _scenario.Message.ShouldNotBeNull().Code.ShouldBeNull();
}
