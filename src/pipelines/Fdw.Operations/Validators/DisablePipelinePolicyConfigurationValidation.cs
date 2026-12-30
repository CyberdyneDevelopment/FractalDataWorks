using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Validation.Configuration;

namespace Fdw.Operations.Validators;

/// <summary>The ConfigurationValidators option for <see cref="DisablePipelinePolicyConfiguration"/> (FDW-9493).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "DisablePipelinePolicyConfiguration")]
public sealed class DisablePipelinePolicyConfigurationValidation : ValidatedConfiguration<DisablePipelinePolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DisablePipelinePolicyConfigurationValidation"/> class.</summary>
    public DisablePipelinePolicyConfigurationValidation()
        : base("DisablePipelinePolicyConfiguration", new DisablePipelinePolicyConfigurationValidator())
    {
    }
}
