using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>ConfigurationCommands TypeOption for the DisableConnection policy type (workflow.DisableConnectionPolicyConfiguration; FDW-9493).</summary>
[TypeOption(typeof(ConfigurationCommands), "DisableConnectionPolicyConfiguration")]
public sealed class DisableConnectionPolicyConfigurationCommand : ConfigurationCommandBase<DisableConnectionPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DisableConnectionPolicyConfigurationCommand"/> class.</summary>
    public DisableConnectionPolicyConfigurationCommand() : base("DisableConnectionPolicyConfiguration") { }
}
