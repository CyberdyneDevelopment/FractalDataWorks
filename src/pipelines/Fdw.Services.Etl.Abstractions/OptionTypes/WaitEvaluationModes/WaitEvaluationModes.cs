using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Abstractions.OptionTypes;

/// <summary>
/// Whether a pipeline or a schedule states evaluations on waiting runs of its own, states none, or takes those of the level above it: Inherit, Own or None (FDW-3161).
/// </summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(WaitEvaluationModeBase), typeof(IWaitEvaluationMode), typeof(WaitEvaluationModes))]
public abstract partial class WaitEvaluationModes : TypeCollectionBase<WaitEvaluationModeBase, IWaitEvaluationMode>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
