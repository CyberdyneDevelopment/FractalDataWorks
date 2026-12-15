using FluentValidation;
using Fdw.Validation;
using Fdw.Operations.Policies;

namespace Fdw.Operations.Validators;

/// <summary>
/// Validator for <see cref="AlertPolicyConfiguration"/>.
/// </summary>
public sealed class AlertPolicyConfigurationValidator : FdwConfigurationValidator<AlertPolicyConfiguration>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AlertPolicyConfigurationValidator"/> class.
    /// </summary>
    public AlertPolicyConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required");

        // No rule asks for a scope (FDW-8222): nothing reads a policy's WorkflowId or ScheduleId to find it (an alert and a failure rule find their policy by
        // name), and a null scope already means "applies to all" (AlertPolicyConfiguration). A policy that states one keeps it.
    }
}
