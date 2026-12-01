using Fdw.Messages;
using Reqnroll;

namespace Fdw.Services.Execution.Abstractions.Tests.Steps;

/// <summary>The steps of ExecutionMessage.feature: a message built directly on the execution base.</summary>
[Binding]
internal sealed class ExecutionMessageSteps
{
    private readonly MessageScenario _scenario;

    public ExecutionMessageSteps(MessageScenario scenario) => _scenario = scenario;

    [When("a message on the execution base is raised with the id {int}, the name {string}, the severity {string}, the text {string}, the code {string} and the category {string}")]
    public void AMessageOnTheExecutionBaseIsRaised(int id, string name, string severity, string text, string code, string category) =>
        _scenario.Message = new TestableExecutionMessage(id, name, Enum.Parse<MessageSeverity>(severity), text, code, category);
}
