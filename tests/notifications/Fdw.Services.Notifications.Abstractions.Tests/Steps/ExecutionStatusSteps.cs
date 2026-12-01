using Reqnroll;

namespace Fdw.Services.Notifications.Abstractions.Tests.Steps;

/// <summary>The steps of ExecutionStatusCondition.feature.</summary>
[Binding]
internal sealed class ExecutionStatusSteps
{
    private readonly NotificationScenario _scenario;

    public ExecutionStatusSteps(NotificationScenario scenario) => _scenario = scenario;

    [Given("the execution status rule")]
    public void TheExecutionStatusRule() => _scenario.Rule = new ExecutionStatusCondition();

    [Given("the run's execution status is {string}")]
    public void TheRunsExecutionStatusIs(string status) => _scenario.Context.ExecutionStatus = status;

    [Given("the expected status is {string}")]
    public void TheExpectedStatusIs(string status) => _scenario.Context.Value = status;
}
