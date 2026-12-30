using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>When a policy acts (FDW-9493).</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(PolicyMomentBase), typeof(IPolicyMoment), typeof(PolicyMoments))]
public abstract partial class PolicyMoments : TypeCollectionBase<PolicyMomentBase, IPolicyMoment>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
