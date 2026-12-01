using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Configuration;
using Fdw.Validation.Configuration;

namespace Fdw.Operations.Validators;

/// <summary>States that <see cref="EvaluationRuleNotificationConfiguration"/> is checked by <see cref="EvaluationRuleNotificationConfigurationValidator"/> when it is written (FDW-4046).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "EvaluationRuleNotificationConfiguration")]
public sealed class EvaluationRuleNotificationConfigurationValidation : ValidatedConfiguration<EvaluationRuleNotificationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationRuleNotificationConfigurationValidation"/> class.</summary>
    public EvaluationRuleNotificationConfigurationValidation()
        : base("EvaluationRuleNotificationConfiguration", new EvaluationRuleNotificationConfigurationValidator())
    {
    }
}
