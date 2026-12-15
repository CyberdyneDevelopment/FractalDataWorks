using Reqnroll;

namespace Fdw.Services.Notifications.Abstractions.Tests.Steps;

/// <summary>The steps of TimeWindowCondition.feature.</summary>
[Binding]
internal sealed class TimeWindowSteps
{
    private readonly NotificationScenario _scenario;

    public TimeWindowSteps(NotificationScenario scenario) => _scenario = scenario;

    [Given("the time window rule")]
    public void TheTimeWindowRule() => _scenario.Rule = new TimeWindowCondition();

    [Given("the window is {int} minutes")]
    public void TheWindowIsMinutes(int minutes) => _scenario.Context.DurationTicks = TimeSpan.FromMinutes(minutes).Ticks;
}
