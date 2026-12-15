using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>ConfigurationCommands TypeOption for the Alert policy type (workflow.AlertPolicyConfiguration; FDW-9493).</summary>
[TypeOption(typeof(ConfigurationCommands), "AlertPolicyConfiguration")]
public sealed class AlertPolicyConfigurationCommand : ConfigurationCommandBase<AlertPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="AlertPolicyConfigurationCommand"/> class.</summary>
    public AlertPolicyConfigurationCommand() : base("AlertPolicyConfiguration") { }
}
