using Fdw.Collections.Attributes;
using Fdw.Configuration;
using Fdw.Services.Configuration;

namespace Fdw.Services.Pipelines.Clients.Commands;

/// <summary>Configuration command for the pipe.PipelineJobDispatch domain table.</summary>
[TypeOption(typeof(ConfigurationCommands), "PipelineJobDispatch")]
public sealed class PipelineJobDispatchConfigurationCommand : ConfigurationCommandBase<DomainConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PipelineJobDispatchConfigurationCommand"/> class.</summary>
    public PipelineJobDispatchConfigurationCommand() : base("PipelineJobDispatch") { }
}
