using Reqnroll;

namespace Fdw.Services.Notifications.Abstractions.Tests.Steps;

/// <summary>The steps of ConsecutiveFailuresCondition.feature.</summary>
[Binding]
internal sealed class ConsecutiveFailuresSteps
{
    private readonly NotificationScenario _scenario;

    public ConsecutiveFailuresSteps(NotificationScenario scenario) => _scenario = scenario;

    [Given("the consecutive failures rule")]
    public void TheConsecutiveFailuresRule() => _scenario.Rule = new ConsecutiveFailuresCondition();

    [Given("the run has failed {int} times in a row")]
    public void TheRunHasFailedTimesInARow(int failures) => _scenario.Context.ConsecutiveFailures = failures;
}
