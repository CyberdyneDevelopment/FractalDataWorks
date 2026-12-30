using System.Linq;
using Fdw.Operations.Policies;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Operations.Validators;

/// <summary>Validates a PauseSchedule policy's configuration (FDW-9493).</summary>
public sealed class PauseSchedulePolicyConfigurationValidator : FdwConfigurationValidator<PauseSchedulePolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PauseSchedulePolicyConfigurationValidator"/> class.</summary>
    public PauseSchedulePolicyConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required");

        RuleFor(x => x.PauseKind)
            .Must(kind => !ReferenceEquals(PauseKinds.ByName(kind), PauseKinds.NotFound))
            .WithMessage(x => $"PauseKind '{x.PauseKind}' is none of: {string.Join(", ", PauseKinds.All().Select(kind => kind.Name))}");

        RuleFor(x => x.PauseMinutes)
            .NotNull()
            .GreaterThan(0)
            .When(x => PauseKinds.ByName(x.PauseKind).TakesMinutes)
            .WithMessage(x => $"The pause kind '{x.PauseKind}' needs PauseMinutes, a number above 0");

        RuleFor(x => x.PauseMinutes)
            .Null()
            .When(x => !PauseKinds.ByName(x.PauseKind).TakesMinutes)
            .WithMessage(x => $"The pause kind '{x.PauseKind}' takes no PauseMinutes");
    }
}
