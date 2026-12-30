using Fdw.Operations.Policies;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Operations.Validators;

/// <summary>Validates a Continue policy's configuration (FDW-9493).</summary>
public sealed class ContinuePolicyConfigurationValidator : FdwConfigurationValidator<ContinuePolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="ContinuePolicyConfigurationValidator"/> class.</summary>
    public ContinuePolicyConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required");
    }
}
