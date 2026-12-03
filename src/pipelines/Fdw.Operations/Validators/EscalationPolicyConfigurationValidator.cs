using FluentValidation;
using Fdw.Validation;
using Fdw.Operations.Configuration;

namespace Fdw.Operations.Validators;

/// <summary>
/// Validator for <see cref="EscalationPolicyImplementationConfiguration"/>.
/// </summary>
public sealed class EscalationPolicyConfigurationValidator : FdwConfigurationValidator<EscalationPolicyImplementationConfiguration>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EscalationPolicyConfigurationValidator"/> class.
    /// </summary>
    public EscalationPolicyConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required");

        // No rule asks for a scope (FDW-8222): nothing reads a policy's WorkflowId or ScheduleId to find it (an alert and a failure rule find their policy by
        // name), and a null scope already means "applies to all" (EscalationPolicyImplementationConfiguration). A policy that states one keeps it.
    }
}
