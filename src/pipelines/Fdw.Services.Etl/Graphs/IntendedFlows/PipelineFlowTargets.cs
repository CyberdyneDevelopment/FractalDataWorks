using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Graphs;

/// <summary>The kinds of target an abstract pipeline's intended flow names: a data set, a data store or a container of a data store (FDW-8724).</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(PipelineFlowTargetBase), typeof(IPipelineFlowTarget), typeof(PipelineFlowTargets))]
public abstract partial class PipelineFlowTargets : TypeCollectionBase<PipelineFlowTargetBase, IPipelineFlowTarget>
{
}
