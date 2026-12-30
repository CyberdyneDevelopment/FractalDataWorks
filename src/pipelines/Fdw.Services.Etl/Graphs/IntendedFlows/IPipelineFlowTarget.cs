using Fdw.Collections;

namespace Fdw.Services.Etl.Graphs;

/// <summary>A kind of target an abstract pipeline's intended flow names (FDW-8724). The kind states which names the flow must carry.</summary>
public interface IPipelineFlowTarget : ITypeOption<int, PipelineFlowTargetBase>
{
    /// <summary>Gets whether a flow of this kind names a data set.</summary>
    bool NamesDataSet { get; }

    /// <summary>Gets whether a flow of this kind names a data store.</summary>
    bool NamesDataStore { get; }

    /// <summary>Gets whether a flow of this kind names a path of its data store.</summary>
    bool NamesPath { get; }

    /// <summary>Gets whether a flow of this kind names a container of its data store.</summary>
    bool NamesContainer { get; }
}
