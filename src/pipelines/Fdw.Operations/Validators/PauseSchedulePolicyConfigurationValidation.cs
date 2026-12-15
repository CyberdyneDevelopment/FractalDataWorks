using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Validation.Configuration;

namespace Fdw.Operations.Validators;

/// <summary>The ConfigurationValidators option for <see cref="PauseSchedulePolicyConfiguration"/> (FDW-9493).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "PauseSchedulePolicyConfiguration")]
public sealed class PauseSchedulePolicyConfigurationValidation : ValidatedConfiguration<PauseSchedulePolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PauseSchedulePolicyConfigurationValidation"/> class.</summary>
    public PauseSchedulePolicyConfigurationValidation()
        : base("PauseSchedulePolicyConfiguration", new PauseSchedulePolicyConfigurationValidator())
    {
    }
}
