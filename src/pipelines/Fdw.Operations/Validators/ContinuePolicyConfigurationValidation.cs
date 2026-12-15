using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Validation.Configuration;

namespace Fdw.Operations.Validators;

/// <summary>The ConfigurationValidators option for <see cref="ContinuePolicyConfiguration"/> (FDW-9493).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "ContinuePolicyConfiguration")]
public sealed class ContinuePolicyConfigurationValidation : ValidatedConfiguration<ContinuePolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="ContinuePolicyConfigurationValidation"/> class.</summary>
    public ContinuePolicyConfigurationValidation()
        : base("ContinuePolicyConfiguration", new ContinuePolicyConfigurationValidator())
    {
    }
}
