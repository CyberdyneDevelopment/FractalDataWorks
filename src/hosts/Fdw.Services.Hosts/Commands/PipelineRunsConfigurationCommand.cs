using Fdw.Collections.Attributes;
using Fdw.Configuration;
using Fdw.Services.Configuration;

namespace Fdw.Services.Hosts.Commands;

/// <summary>ConfigurationCommands TypeOption for the PipelineRuns domain records.</summary>
[TypeOption(typeof(ConfigurationCommands), "PipelineRuns")]
public sealed class PipelineRunsConfigurationCommand : ConfigurationCommandBase<DomainConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PipelineRunsConfigurationCommand"/> class.</summary>
    public PipelineRunsConfigurationCommand() : base("PipelineRuns") { }
}
