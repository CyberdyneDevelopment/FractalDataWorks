using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;

namespace Fdw.Services.Etl.Graphs.Commands;

/// <summary>The configuration command of the intended flows of an abstract pipeline, which target <c>pipe.PipelineIntendedFlow</c> (FDW-8724).</summary>
[TypeOption(typeof(ConfigurationCommands), "PipelineIntendedFlow")]
public sealed class PipelineIntendedFlowConfigurationCommand : ConfigurationCommandBase<PipelineIntendedFlowConfiguration>
{
    /// <summary>Initializes the command targeting the PipelineIntendedFlow table.</summary>
    public PipelineIntendedFlowConfigurationCommand() : base("PipelineIntendedFlow") { }
}
