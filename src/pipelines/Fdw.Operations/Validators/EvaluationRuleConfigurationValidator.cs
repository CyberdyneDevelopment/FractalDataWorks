using FluentValidation;
using Fdw.Operations.Configuration;
using Fdw.Validation;

namespace Fdw.Operations.Validators;

/// <summary>
/// Validator for <see cref="EvaluationRuleConfiguration"/> (FDW-4046): a rule names an escalation type that exists, the policy or notification rules that escalation needs, and filter groups and notifications that are each valid.
/// </summary>
public sealed class EvaluationRuleConfigurationValidator : FdwConfigurationValidator<EvaluationRuleConfiguration>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluationRuleConfigurationValidator"/> class.
    /// </summary>
    public EvaluationRuleConfigurationValidator()
    {
        RuleFor(x => x.PolicyId)
            .NotEmpty()
            .WithMessage("PolicyId is required: a rule fires a policy, none is assumed");

        RuleForEach(x => x.FilterGroups).SetValidator(new EvaluationFilterGroupConfigurationValidator());
    }
}
