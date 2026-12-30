using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Validation.Configuration;

namespace Fdw.Operations.Validators;

/// <summary>The ConfigurationValidators option for <see cref="DisableConnectionPolicyConfiguration"/> (FDW-9493).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "DisableConnectionPolicyConfiguration")]
public sealed class DisableConnectionPolicyConfigurationValidation : ValidatedConfiguration<DisableConnectionPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DisableConnectionPolicyConfigurationValidation"/> class.</summary>
    public DisableConnectionPolicyConfigurationValidation()
        : base("DisableConnectionPolicyConfiguration", new DisableConnectionPolicyConfigurationValidator())
    {
    }
}
