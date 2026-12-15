using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Buffering;

/// <summary>
/// Where a buffered writer writes and whose end drains it (FDW-9639): a run, whose end drains the writers of the run before it reads what they wrote,
/// or the host, whose writers each write in a scope of their own and are drained when the host stops.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(BufferScopeBase), typeof(IBufferScope), typeof(BufferScopes))]
public abstract partial class BufferScopes : TypeCollectionBase<BufferScopeBase, IBufferScope>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
