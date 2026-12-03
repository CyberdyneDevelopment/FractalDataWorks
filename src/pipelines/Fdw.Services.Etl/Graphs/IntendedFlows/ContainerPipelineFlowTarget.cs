using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Graphs;

/// <summary>The flow names a container: its data store, its path and its name.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PipelineFlowTargets), "Container")]
public sealed class ContainerPipelineFlowTarget : PipelineFlowTargetBase
{
    /// <summary>Initializes a new instance of the <see cref="ContainerPipelineFlowTarget"/> class.</summary>
    public ContainerPipelineFlowTarget() : base("Container", namesDataSet: false, namesDataStore: true, namesPath: true, namesContainer: true)
    {
    }
}
