using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>ConfigurationCommands TypeOption for the notification rules of a Notify policy (workflow.NotifyPolicyRule; FDW-9493).</summary>
[TypeOption(typeof(ConfigurationCommands), "NotifyPolicyRule")]
public sealed class NotifyPolicyRuleConfigurationCommand : ConfigurationCommandBase<NotifyPolicyRuleConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="NotifyPolicyRuleConfigurationCommand"/> class.</summary>
    public NotifyPolicyRuleConfigurationCommand() : base("NotifyPolicyRule") { }
}
