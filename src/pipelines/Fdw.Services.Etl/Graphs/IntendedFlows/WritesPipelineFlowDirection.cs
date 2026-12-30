using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Graphs;

/// <summary>The pipeline writes its target.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PipelineFlowDirections), "Writes")]
public sealed class WritesPipelineFlowDirection : PipelineFlowDirectionBase
{
    /// <summary>Initializes a new instance of the <see cref="WritesPipelineFlowDirection"/> class.</summary>
    public WritesPipelineFlowDirection() : base("Writes", pipelineReads: false)
    {
    }
}
