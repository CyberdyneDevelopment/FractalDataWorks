using System;
using System.Linq;
using Fdw.Operations.Configuration;
using Fdw.Operations.Validators;
using FluentValidation.Results;
using Reqnroll;
using Shouldly;

namespace Fdw.Operations.Tests.Steps;

/// <summary>The steps of EscalationPolicyScope.feature (FDW-8222): the real validator over a policy that states the scope the scenario says.</summary>
[Binding]
internal sealed class EscalationPolicyScopeSteps
{
    private EscalationPolicyImplementationConfiguration? _policy;
    private ValidationResult? _result;

    [Given("an escalation policy named {string}")]
    public void PolicyNamed(string name)
        => _policy = new EscalationPolicyImplementationConfiguration { Id = Guid.NewGuid(), Name = name };

    [Given("the policy states a workflow")]
    public void StatesAWorkflow() => Policy().WorkflowId = Guid.NewGuid();

    [Given("the policy states a schedule")]
    public void StatesASchedule() => Policy().ScheduleId = Guid.NewGuid();

    [When("the policy is validated")]
    public void Validated() => _result = new EscalationPolicyConfigurationValidator().Validate(Policy());

    [Then("the policy is valid")]
    public void IsValid() => Result().IsValid.ShouldBeTrue(string.Join("; ", Result().Errors.Select(error => error.ErrorMessage)));

    [Then("the policy is refused and says {string}")]
    public void IsRefused(string message)
    {
        Result().IsValid.ShouldBeFalse();
        Result().Errors.Select(error => error.ErrorMessage).ShouldContain(message);
    }

    [Then("the refusal does not mention a scope")]
    public void NoScope()
        => Result().Errors.ShouldNotContain(error => error.ErrorMessage.Contains("Scope", StringComparison.OrdinalIgnoreCase)
            || error.PropertyName.Contains("Scope", StringComparison.OrdinalIgnoreCase));

    private EscalationPolicyImplementationConfiguration Policy() => _policy.ShouldNotBeNull();

    private ValidationResult Result() => _result.ShouldNotBeNull();
}
