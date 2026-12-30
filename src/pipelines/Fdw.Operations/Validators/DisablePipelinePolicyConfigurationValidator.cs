using Fdw.Operations.Policies;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Operations.Validators;

/// <summary>Validates a DisablePipeline policy's configuration (FDW-9493).</summary>
public sealed class DisablePipelinePolicyConfigurationValidator : FdwConfigurationValidator<DisablePipelinePolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DisablePipelinePolicyConfigurationValidator"/> class.</summary>
    public DisablePipelinePolicyConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required");
    }
}
