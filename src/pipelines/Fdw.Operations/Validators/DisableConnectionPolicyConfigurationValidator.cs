using Fdw.Operations.Policies;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Operations.Validators;

/// <summary>Validates a DisableConnection policy's configuration (FDW-9493).</summary>
public sealed class DisableConnectionPolicyConfigurationValidator : FdwConfigurationValidator<DisableConnectionPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DisableConnectionPolicyConfigurationValidator"/> class.</summary>
    public DisableConnectionPolicyConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required");
    }
}
