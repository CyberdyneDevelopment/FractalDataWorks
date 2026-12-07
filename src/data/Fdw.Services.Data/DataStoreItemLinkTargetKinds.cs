using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Data;

/// <summary>
/// The link target kinds that live inside a data store's tree (FDW-8979): a path and a container. A path and a container are children of a store, not domains of their own,
/// so the citation check cannot answer for them; <see cref="DataStoreItemLinkTargetSource"/> asks the store provider instead, and these options say how a store holds each.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(DataStoreItemLinkTargetKindBase), typeof(IDataStoreItemLinkTargetKind), typeof(DataStoreItemLinkTargetKinds))]
public abstract partial class DataStoreItemLinkTargetKinds : TypeCollectionBase<DataStoreItemLinkTargetKindBase, IDataStoreItemLinkTargetKind>
{
}
