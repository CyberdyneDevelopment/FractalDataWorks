using Fdw.Collections;

namespace Fdw.Services.Etl.Graphs;

/// <summary>A direction an abstract pipeline's intended flow runs in (FDW-8724).</summary>
public interface IPipelineFlowDirection : ITypeOption<int, PipelineFlowDirectionBase>
{
    /// <summary>Gets whether the pipeline reads the target: the data goes from the target into the pipeline. Otherwise it goes from the pipeline into the target.</summary>
    bool PipelineReads { get; }
}
