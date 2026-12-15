using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;
using Fdw.Services.Pipelines.Clients.Configuration;

namespace Fdw.Services.Pipelines.Clients.Commands;

/// <summary>Configuration command for the pipe.PipelineJobDispatchConfiguration implementation table.</summary>
[TypeOption(typeof(ConfigurationCommands), "PipelineJobDispatchConfiguration")]
public sealed class PipelineJobDispatchImplementationConfigurationCommand : ConfigurationCommandBase<PipelineJobDispatchConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PipelineJobDispatchImplementationConfigurationCommand"/> class.</summary>
    public PipelineJobDispatchImplementationConfigurationCommand() : base("PipelineJobDispatchConfiguration") { }
}
