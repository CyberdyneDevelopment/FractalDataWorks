using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Validation.Configuration;

namespace Fdw.Operations.Validators;

/// <summary>The ConfigurationValidators option for <see cref="StopRunPolicyConfiguration"/> (FDW-9493).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "StopRunPolicyConfiguration")]
public sealed class StopRunPolicyConfigurationValidation : ValidatedConfiguration<StopRunPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="StopRunPolicyConfigurationValidation"/> class.</summary>
    public StopRunPolicyConfigurationValidation()
        : base("StopRunPolicyConfiguration", new StopRunPolicyConfigurationValidator())
    {
    }
}
