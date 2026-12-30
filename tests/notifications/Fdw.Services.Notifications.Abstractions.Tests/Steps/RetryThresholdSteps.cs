using Reqnroll;

namespace Fdw.Services.Notifications.Abstractions.Tests.Steps;

/// <summary>The steps of RetryThresholdCondition.feature.</summary>
[Binding]
internal sealed class RetryThresholdSteps
{
    private readonly NotificationScenario _scenario;

    public RetryThresholdSteps(NotificationScenario scenario) => _scenario = scenario;

    [Given("the retry threshold rule")]
    public void TheRetryThresholdRule() => _scenario.Rule = new RetryThresholdCondition();

    [Given("the run has been retried {int} times")]
    public void TheRunHasBeenRetriedTimes(int retries) => _scenario.Context.RetryCount = retries;
}
