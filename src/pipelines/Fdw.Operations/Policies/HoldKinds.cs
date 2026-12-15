using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Policies;

/// <summary>How long a HoldNewRuns policy holds new runs (FDW-9493).</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(HoldKindBase), typeof(IHoldKind), typeof(HoldKinds))]
public abstract partial class HoldKinds : TypeCollectionBase<HoldKindBase, IHoldKind>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
