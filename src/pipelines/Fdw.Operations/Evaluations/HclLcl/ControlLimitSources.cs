using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>Where an HCL-LCL evaluation's control limits come from (FDW-9501): Stated by the evaluation, or Computed from the samples it keeps of the fact.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(ControlLimitSourceBase), typeof(IControlLimitSource), typeof(ControlLimitSources))]
public abstract partial class ControlLimitSources : TypeCollectionBase<ControlLimitSourceBase, IControlLimitSource>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
