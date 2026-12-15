using Fdw.Collections;

namespace Fdw.Services.Etl.Graphs;

/// <summary>The base of the options of <see cref="PipelineFlowDirections"/> (FDW-8724).</summary>
public abstract class PipelineFlowDirectionBase : TypeOptionBase<PipelineFlowDirectionBase>, IPipelineFlowDirection
{
    /// <summary>Initializes a new instance of the <see cref="PipelineFlowDirectionBase"/> class; the generator's not-found option.</summary>
    protected PipelineFlowDirectionBase()
        : this(string.Empty, false)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PipelineFlowDirectionBase"/> class.</summary>
    /// <param name="name">The option's name.</param>
    /// <param name="pipelineReads">Whether the pipeline reads the target.</param>
    protected PipelineFlowDirectionBase(string name, bool pipelineReads)
        : base(name)
    {
        PipelineReads = pipelineReads;
    }

    /// <inheritdoc />
    public bool PipelineReads { get; }
}
