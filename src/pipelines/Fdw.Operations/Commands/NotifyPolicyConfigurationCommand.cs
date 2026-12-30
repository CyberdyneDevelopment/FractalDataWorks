using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>ConfigurationCommands TypeOption for the Notify policy type (workflow.NotifyPolicyConfiguration; FDW-9493).</summary>
[TypeOption(typeof(ConfigurationCommands), "NotifyPolicyConfiguration")]
public sealed class NotifyPolicyConfigurationCommand : ConfigurationCommandBase<NotifyPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="NotifyPolicyConfigurationCommand"/> class.</summary>
    public NotifyPolicyConfigurationCommand() : base("NotifyPolicyConfiguration") { }
}
