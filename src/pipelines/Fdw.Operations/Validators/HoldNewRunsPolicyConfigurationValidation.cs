using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Validation.Configuration;

namespace Fdw.Operations.Validators;

/// <summary>The ConfigurationValidators option for <see cref="HoldNewRunsPolicyConfiguration"/> (FDW-9493).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "HoldNewRunsPolicyConfiguration")]
public sealed class HoldNewRunsPolicyConfigurationValidation : ValidatedConfiguration<HoldNewRunsPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="HoldNewRunsPolicyConfigurationValidation"/> class.</summary>
    public HoldNewRunsPolicyConfigurationValidation()
        : base("HoldNewRunsPolicyConfiguration", new HoldNewRunsPolicyConfigurationValidator())
    {
    }
}
