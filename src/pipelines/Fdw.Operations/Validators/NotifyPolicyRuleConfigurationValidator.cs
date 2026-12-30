using Fdw.Operations.Policies;
using Fdw.Validation;
using FluentValidation;

namespace Fdw.Operations.Validators;

/// <summary>Validates one notification rule of a Notify policy (FDW-9493).</summary>
public sealed class NotifyPolicyRuleConfigurationValidator : FdwConfigurationValidator<NotifyPolicyRuleConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="NotifyPolicyRuleConfigurationValidator"/> class.</summary>
    public NotifyPolicyRuleConfigurationValidator()
    {
        RuleFor(x => x.NotificationRuleId)
            .NotEmpty()
            .WithMessage("NotificationRuleId is required");

        RuleFor(x => x.Ordinal)
            .GreaterThanOrEqualTo(1)
            .WithMessage("Ordinal starts at 1");
    }
}
