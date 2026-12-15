using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>ConfigurationCommands TypeOption for the recipients of an Alert policy level (workflow.AlertPolicyLevelRecipient; FDW-9493).</summary>
[TypeOption(typeof(ConfigurationCommands), "AlertPolicyLevelRecipient")]
public sealed class AlertPolicyLevelRecipientConfigurationCommand : ConfigurationCommandBase<AlertPolicyLevelRecipientConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="AlertPolicyLevelRecipientConfigurationCommand"/> class.</summary>
    public AlertPolicyLevelRecipientConfigurationCommand() : base("AlertPolicyLevelRecipient") { }
}
