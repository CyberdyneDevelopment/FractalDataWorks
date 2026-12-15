using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>ConfigurationCommands TypeOption for the levels of an Alert policy (workflow.AlertPolicyLevel; FDW-9493).</summary>
[TypeOption(typeof(ConfigurationCommands), "AlertPolicyLevel")]
public sealed class AlertPolicyLevelConfigurationCommand : ConfigurationCommandBase<AlertPolicyLevelConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="AlertPolicyLevelConfigurationCommand"/> class.</summary>
    public AlertPolicyLevelConfigurationCommand() : base("AlertPolicyLevel") { }
}
