using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Graphs;

/// <summary>The pipeline reads its target.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PipelineFlowDirections), "Reads")]
public sealed class ReadsPipelineFlowDirection : PipelineFlowDirectionBase
{
    /// <summary>Initializes a new instance of the <see cref="ReadsPipelineFlowDirection"/> class.</summary>
    public ReadsPipelineFlowDirection() : base("Reads", pipelineReads: true)
    {
    }
}
