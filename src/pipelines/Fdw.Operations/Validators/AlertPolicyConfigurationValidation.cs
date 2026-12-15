using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;
using Fdw.Operations.Policies;

namespace Fdw.Operations.Validators;

/// <summary>States that <see cref="AlertPolicyConfiguration"/> is checked by <see cref="AlertPolicyConfigurationValidator"/> when it is written (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "AlertPolicyConfiguration")]
public sealed class AlertPolicyConfigurationValidation : ValidatedConfiguration<AlertPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="AlertPolicyConfigurationValidation"/> class.</summary>
    public AlertPolicyConfigurationValidation()
        : base("AlertPolicyConfiguration", new AlertPolicyConfigurationValidator())
    {
    }
}
