using System;
using System.Linq;
using Fdw.Operations.Validators;
using FluentValidation.Results;
using Reqnroll;
using Fdw.Operations.Policies;

namespace Fdw.Operations.Tests.Steps;

/// <summary>The steps of EscalationPolicyScope.feature (FDW-8222, FDW-9493): the real validator over an Alert policy that states the scope the scenario says.</summary>
[Binding]
internal sealed class EscalationPolicyScopeSteps
{
    private AlertPolicyConfiguration? _policy;
    private ValidationResult? _result;

    [Given("an Alert policy named {string}")]
    public void PolicyNamed(string name)
        => _policy = new AlertPolicyConfiguration { Id = Guid.NewGuid(), Name = name };

    [Given("the policy states a workflow")]
    public void StatesAWorkflow() => Policy().WorkflowId = Guid.NewGuid();

    [Given("the policy states a schedule")]
    public void StatesASchedule() => Policy().ScheduleId = Guid.NewGuid();

    [When("the policy is validated")]
    public void Validated() => _result = new AlertPolicyConfigurationValidator().Validate(Policy());

    [Then("the policy is valid")]
    public void IsValid() => Assert.True(Result().IsValid, string.Join("; ", Result().Errors.Select(error => error.ErrorMessage)));

    [Then("the policy is refused and says {string}")]
    public void IsRefused(string message)
    {
        Assert.False(Result().IsValid);
        Assert.Contains(message, Result().Errors.Select(error => error.ErrorMessage));
    }

    [Then("the refusal does not mention a scope")]
    public void NoScope()
        => Assert.DoesNotContain(Result().Errors, error => error.ErrorMessage.Contains("Scope", StringComparison.OrdinalIgnoreCase)
            || error.PropertyName.Contains("Scope", StringComparison.OrdinalIgnoreCase));

    private AlertPolicyConfiguration Policy() => Assert.IsType<AlertPolicyConfiguration>(_policy);

    private ValidationResult Result() => Assert.IsType<ValidationResult>(_result);
}
