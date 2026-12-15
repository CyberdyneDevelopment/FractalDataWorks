using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>How a pipeline run ends (FDW-9496): the codes a run is closed with, and Failed and TimedOut, the outcomes a PipelineRun evaluation counts.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(PipelineRunOutcomeBase), typeof(IPipelineRunOutcome), typeof(PipelineRunOutcomes))]
public abstract partial class PipelineRunOutcomes : TypeCollectionBase<PipelineRunOutcomeBase, IPipelineRunOutcome>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
