using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>ConfigurationCommands TypeOption for the StopRun policy type (workflow.StopRunPolicyConfiguration; FDW-9493).</summary>
[TypeOption(typeof(ConfigurationCommands), "StopRunPolicyConfiguration")]
public sealed class StopRunPolicyConfigurationCommand : ConfigurationCommandBase<StopRunPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="StopRunPolicyConfigurationCommand"/> class.</summary>
    public StopRunPolicyConfigurationCommand() : base("StopRunPolicyConfiguration") { }
}
