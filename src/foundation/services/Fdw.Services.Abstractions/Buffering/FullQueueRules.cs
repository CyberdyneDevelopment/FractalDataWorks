using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Buffering;

/// <summary>
/// What a call into a buffered writer's full queue does (FDW-9639): wait for room, or be refused and logged. There is no default: each registration
/// of a writer states its rule.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(FullQueueRuleBase), typeof(IFullQueueRule), typeof(FullQueueRules))]
public abstract partial class FullQueueRules : TypeCollectionBase<FullQueueRuleBase, IFullQueueRule>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
