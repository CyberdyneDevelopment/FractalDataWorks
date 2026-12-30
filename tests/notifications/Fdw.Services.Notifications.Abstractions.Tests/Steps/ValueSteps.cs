using Reqnroll;

namespace Fdw.Services.Notifications.Abstractions.Tests.Steps;

/// <summary>The steps of ValueCondition.feature.</summary>
[Binding]
internal sealed class ValueSteps
{
    private readonly NotificationScenario _scenario;

    public ValueSteps(NotificationScenario scenario) => _scenario = scenario;

    [Given("the value rule")]
    public void TheValueRule() => _scenario.Rule = new ValueCondition();

    [Given("the operator is {string}")]
    public void TheOperatorIs(string operatorName) => _scenario.Context.Operator = operatorName;

    [Given("the comparison value is {string}")]
    public void TheComparisonValueIs(string value) => _scenario.Context.Value = value;

    [Given("the actual value is {string}")]
    public void TheActualValueIs(string value) => _scenario.Context.ActualValue = value;
}
