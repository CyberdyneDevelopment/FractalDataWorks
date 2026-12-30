using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;
using Fdw.Services.Hosts.Configuration;

namespace Fdw.Services.Hosts.Commands;

/// <summary>Reads and writes the Host implementation rows of the PipelineRuns domain.</summary>
[TypeOption(typeof(ConfigurationCommands), "HostPipelineRunsConfiguration")]
public sealed class HostPipelineRunsConfigurationCommand : ConfigurationCommandBase<HostPipelineRunsConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="HostPipelineRunsConfigurationCommand"/> class.</summary>
    public HostPipelineRunsConfigurationCommand()
        : base("HostPipelineRunsConfiguration")
    {
    }
}
