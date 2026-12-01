using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Configuration;
using Fdw.Validation.Configuration;

namespace Fdw.Operations.Validators;

/// <summary>States that <see cref="EvaluationFilterGroupConfiguration"/> is checked by <see cref="EvaluationFilterGroupConfigurationValidator"/> when it is written (FDW-4046).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "EvaluationFilterGroupConfiguration")]
public sealed class EvaluationFilterGroupConfigurationValidation : ValidatedConfiguration<EvaluationFilterGroupConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationFilterGroupConfigurationValidation"/> class.</summary>
    public EvaluationFilterGroupConfigurationValidation()
        : base("EvaluationFilterGroupConfiguration", new EvaluationFilterGroupConfigurationValidator())
    {
    }
}
