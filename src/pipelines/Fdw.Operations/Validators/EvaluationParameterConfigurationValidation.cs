using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Configuration;
using Fdw.Validation.Configuration;

namespace Fdw.Operations.Validators;

/// <summary>States that <see cref="EvaluationParameterConfiguration"/> is checked by <see cref="EvaluationParameterConfigurationValidator"/> when it is written (FDW-4046).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "EvaluationParameterConfiguration")]
public sealed class EvaluationParameterConfigurationValidation : ValidatedConfiguration<EvaluationParameterConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationParameterConfigurationValidation"/> class.</summary>
    public EvaluationParameterConfigurationValidation()
        : base("EvaluationParameterConfiguration", new EvaluationParameterConfigurationValidator())
    {
    }
}
