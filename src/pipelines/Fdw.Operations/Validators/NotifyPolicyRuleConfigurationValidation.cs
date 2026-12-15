using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Validation.Configuration;

namespace Fdw.Operations.Validators;

/// <summary>The ConfigurationValidators option for <see cref="NotifyPolicyRuleConfiguration"/> (FDW-9493).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "NotifyPolicyRuleConfiguration")]
public sealed class NotifyPolicyRuleConfigurationValidation : ValidatedConfiguration<NotifyPolicyRuleConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="NotifyPolicyRuleConfigurationValidation"/> class.</summary>
    public NotifyPolicyRuleConfigurationValidation()
        : base("NotifyPolicyRuleConfiguration", new NotifyPolicyRuleConfigurationValidator())
    {
    }
}
