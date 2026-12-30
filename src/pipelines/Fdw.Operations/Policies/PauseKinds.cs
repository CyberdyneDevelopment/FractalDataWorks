using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Policies;

/// <summary>How long a PauseSchedule policy pauses its schedule (FDW-9493).</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(PauseKindBase), typeof(IPauseKind), typeof(PauseKinds))]
public abstract partial class PauseKinds : TypeCollectionBase<PauseKindBase, IPauseKind>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
