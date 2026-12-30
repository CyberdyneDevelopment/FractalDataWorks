using Reqnroll;

namespace Fdw.Services.Notifications.Abstractions.Tests.Steps;

/// <summary>The steps of DurationExceededCondition.feature.</summary>
[Binding]
internal sealed class DurationExceededSteps
{
    private readonly NotificationScenario _scenario;

    public DurationExceededSteps(NotificationScenario scenario) => _scenario = scenario;

    [Given("the duration exceeded rule")]
    public void TheDurationExceededRule() => _scenario.Rule = new DurationExceededCondition();

    [Given("the duration threshold is {int} minutes")]
    public void TheDurationThresholdIsMinutes(int minutes) => _scenario.Context.DurationTicks = TimeSpan.FromMinutes(minutes).Ticks;
}
