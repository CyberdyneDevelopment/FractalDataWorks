using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;
using Fdw.Operations.Policies;

namespace Fdw.Operations.Validators;

/// <summary>States that <see cref="AlertPolicyLevelConfiguration"/> (and what derives from or implements it) is checked by <see cref="AlertPolicyLevelConfigurationValidator"/> when it is written (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "AlertPolicyLevelConfiguration")]
public sealed class AlertPolicyLevelConfigurationValidation : ValidatedConfiguration<AlertPolicyLevelConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="AlertPolicyLevelConfigurationValidation"/> class.</summary>
    public AlertPolicyLevelConfigurationValidation()
        : base("AlertPolicyLevelConfiguration", new AlertPolicyLevelConfigurationValidator())
    {
    }
}
