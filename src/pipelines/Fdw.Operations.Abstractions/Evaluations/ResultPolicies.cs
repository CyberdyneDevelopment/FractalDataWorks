using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>The consequences an evaluation rule can fire (FDW-3936): Alert, Notify, StopRun, DisablePipeline and DisableConnection.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(ResultPolicyBase), typeof(IResultPolicy), typeof(ResultPolicies))]
public abstract partial class ResultPolicies : TypeCollectionBase<ResultPolicyBase, IResultPolicy>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
