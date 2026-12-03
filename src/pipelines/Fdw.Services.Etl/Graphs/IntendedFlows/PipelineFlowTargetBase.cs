using Fdw.Collections;

namespace Fdw.Services.Etl.Graphs;

/// <summary>The base of the options of <see cref="PipelineFlowTargets"/> (FDW-8724).</summary>
public abstract class PipelineFlowTargetBase : TypeOptionBase<PipelineFlowTargetBase>, IPipelineFlowTarget
{
    /// <summary>Initializes a new instance of the <see cref="PipelineFlowTargetBase"/> class; the generator's not-found option.</summary>
    protected PipelineFlowTargetBase()
        : this(string.Empty, false, false, false, false)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PipelineFlowTargetBase"/> class.</summary>
    /// <param name="name">The option's name.</param>
    /// <param name="namesDataSet">Whether a flow of this kind names a data set.</param>
    /// <param name="namesDataStore">Whether a flow of this kind names a data store.</param>
    /// <param name="namesPath">Whether a flow of this kind names a path.</param>
    /// <param name="namesContainer">Whether a flow of this kind names a container.</param>
    protected PipelineFlowTargetBase(string name, bool namesDataSet, bool namesDataStore, bool namesPath, bool namesContainer)
        : base(name)
    {
        NamesDataSet = namesDataSet;
        NamesDataStore = namesDataStore;
        NamesPath = namesPath;
        NamesContainer = namesContainer;
    }

    /// <inheritdoc />
    public bool NamesDataSet { get; }

    /// <inheritdoc />
    public bool NamesDataStore { get; }

    /// <inheritdoc />
    public bool NamesPath { get; }

    /// <inheritdoc />
    public bool NamesContainer { get; }
}
