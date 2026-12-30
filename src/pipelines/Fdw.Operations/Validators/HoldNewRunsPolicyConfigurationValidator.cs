using System.Linq;
using Fdw.Operations.Policies;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Operations.Validators;

/// <summary>Validates a HoldNewRuns policy's configuration (FDW-9493).</summary>
public sealed class HoldNewRunsPolicyConfigurationValidator : FdwConfigurationValidator<HoldNewRunsPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="HoldNewRunsPolicyConfigurationValidator"/> class.</summary>
    public HoldNewRunsPolicyConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required");

        RuleFor(x => x.HoldKind)
            .Must(kind => !ReferenceEquals(HoldKinds.ByName(kind), HoldKinds.NotFound))
            .WithMessage(x => $"HoldKind '{x.HoldKind}' is none of: {string.Join(", ", HoldKinds.All().Select(kind => kind.Name))}");

        RuleFor(x => x.HoldMinutes)
            .NotNull()
            .GreaterThan(0)
            .When(x => HoldKinds.ByName(x.HoldKind).TakesMinutes)
            .WithMessage(x => $"The hold kind '{x.HoldKind}' needs HoldMinutes, a number above 0");

        RuleFor(x => x.HoldMinutes)
            .Null()
            .When(x => !HoldKinds.ByName(x.HoldKind).TakesMinutes)
            .WithMessage(x => $"The hold kind '{x.HoldKind}' takes no HoldMinutes");
    }
}
