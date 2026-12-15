using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Configuration;
using Fdw.Validation.Configuration;

namespace Fdw.Operations.Validators;

/// <summary>States that <see cref="EvaluationFilterConditionConfiguration"/> is checked by <see cref="EvaluationFilterConditionConfigurationValidator"/> when it is written (FDW-4046).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "EvaluationFilterConditionConfiguration")]
public sealed class EvaluationFilterConditionConfigurationValidation : ValidatedConfiguration<EvaluationFilterConditionConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationFilterConditionConfigurationValidation"/> class.</summary>
    public EvaluationFilterConditionConfigurationValidation()
        : base("EvaluationFilterConditionConfiguration", new EvaluationFilterConditionConfigurationValidator())
    {
    }
}
