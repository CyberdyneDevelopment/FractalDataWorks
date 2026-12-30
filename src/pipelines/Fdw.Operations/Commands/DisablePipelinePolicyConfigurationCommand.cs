using Fdw.Collections.Attributes;
using Fdw.Operations.Policies;
using Fdw.Services.Configuration;

namespace Fdw.Operations.Commands;

/// <summary>ConfigurationCommands TypeOption for the DisablePipeline policy type (workflow.DisablePipelinePolicyConfiguration; FDW-9493).</summary>
[TypeOption(typeof(ConfigurationCommands), "DisablePipelinePolicyConfiguration")]
public sealed class DisablePipelinePolicyConfigurationCommand : ConfigurationCommandBase<DisablePipelinePolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DisablePipelinePolicyConfigurationCommand"/> class.</summary>
    public DisablePipelinePolicyConfigurationCommand() : base("DisablePipelinePolicyConfiguration") { }
}
