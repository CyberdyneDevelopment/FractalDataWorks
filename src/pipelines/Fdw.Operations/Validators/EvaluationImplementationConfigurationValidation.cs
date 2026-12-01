using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Configuration;
using Fdw.Validation.Configuration;

namespace Fdw.Operations.Validators;

/// <summary>States that <see cref="EvaluationImplementationConfiguration"/> is checked by <see cref="EvaluationImplementationConfigurationValidator"/> when it is written (FDW-4046).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "EvaluationImplementationConfiguration")]
public sealed class EvaluationImplementationConfigurationValidation : ValidatedConfiguration<EvaluationImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationImplementationConfigurationValidation"/> class.</summary>
    public EvaluationImplementationConfigurationValidation()
        : base("EvaluationImplementationConfiguration", new EvaluationImplementationConfigurationValidator())
    {
    }
}
