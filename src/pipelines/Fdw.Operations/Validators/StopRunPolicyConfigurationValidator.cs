using Fdw.Operations.Policies;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Operations.Validators;

/// <summary>Validates a StopRun policy's configuration (FDW-9493).</summary>
public sealed class StopRunPolicyConfigurationValidator : FdwConfigurationValidator<StopRunPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="StopRunPolicyConfigurationValidator"/> class.</summary>
    public StopRunPolicyConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required");
    }
}
