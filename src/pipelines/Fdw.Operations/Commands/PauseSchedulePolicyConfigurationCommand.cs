using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>ConfigurationCommands TypeOption for the PauseSchedule policy type (workflow.PauseSchedulePolicyConfiguration; FDW-9493).</summary>
[TypeOption(typeof(ConfigurationCommands), "PauseSchedulePolicyConfiguration")]
public sealed class PauseSchedulePolicyConfigurationCommand : ConfigurationCommandBase<PauseSchedulePolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PauseSchedulePolicyConfigurationCommand"/> class.</summary>
    public PauseSchedulePolicyConfigurationCommand() : base("PauseSchedulePolicyConfiguration") { }
}
