using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Graphs;

/// <summary>The directions an abstract pipeline's intended flow runs in: it reads its target or writes it (FDW-8724).</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(PipelineFlowDirectionBase), typeof(IPipelineFlowDirection), typeof(PipelineFlowDirections))]
public abstract partial class PipelineFlowDirections : TypeCollectionBase<PipelineFlowDirectionBase, IPipelineFlowDirection>
{
}
