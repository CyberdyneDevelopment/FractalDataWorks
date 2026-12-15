using System.Linq;
using Fdw.Operations.Policies;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Operations.Validators;

/// <summary>Validates a Notify policy's configuration (FDW-9493).</summary>
public sealed class NotifyPolicyConfigurationValidator : FdwConfigurationValidator<NotifyPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="NotifyPolicyConfigurationValidator"/> class.</summary>
    public NotifyPolicyConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty()
            .WithMessage("Name is required");

        RuleFor(x => x.Rules)
            .NotEmpty()
            .WithMessage("A Notify policy sends at least one notification rule");

        RuleFor(x => x.Rules)
            .Must(rules => rules.Select(rule => rule.Ordinal).Distinct().Count() == rules.Count)
            .WithMessage("The Ordinal of each notification rule must differ from the others");

        RuleForEach(x => x.Rules).SetValidator(new NotifyPolicyRuleConfigurationValidator());
    }
}
