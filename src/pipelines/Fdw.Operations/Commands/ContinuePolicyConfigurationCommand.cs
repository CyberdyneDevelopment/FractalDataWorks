using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>ConfigurationCommands TypeOption for the Continue policy type (workflow.ContinuePolicyConfiguration; FDW-9493).</summary>
[TypeOption(typeof(ConfigurationCommands), "ContinuePolicyConfiguration")]
public sealed class ContinuePolicyConfigurationCommand : ConfigurationCommandBase<ContinuePolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="ContinuePolicyConfigurationCommand"/> class.</summary>
    public ContinuePolicyConfigurationCommand() : base("ContinuePolicyConfiguration") { }
}
