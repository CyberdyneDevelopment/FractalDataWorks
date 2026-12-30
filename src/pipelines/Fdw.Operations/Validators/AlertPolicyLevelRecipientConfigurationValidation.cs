using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;
using Fdw.Operations.Policies;

namespace Fdw.Operations.Validators;

/// <summary>States that <see cref="AlertPolicyLevelRecipientConfiguration"/> (and what derives from or implements it) is checked by <see cref="AlertPolicyLevelRecipientConfigurationValidator"/> when it is written (FDW-3541).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "AlertPolicyLevelRecipientConfiguration")]
public sealed class AlertPolicyLevelRecipientConfigurationValidation : ValidatedConfiguration<AlertPolicyLevelRecipientConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="AlertPolicyLevelRecipientConfigurationValidation"/> class.</summary>
    public AlertPolicyLevelRecipientConfigurationValidation()
        : base("AlertPolicyLevelRecipientConfiguration", new AlertPolicyLevelRecipientConfigurationValidator())
    {
    }
}
