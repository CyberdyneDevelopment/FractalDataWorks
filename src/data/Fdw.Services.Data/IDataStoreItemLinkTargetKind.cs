using Fdw.Collections;
using Fdw.Services.Connections;

namespace Fdw.Services.Data;

/// <summary>A kind of target a document can be linked to that lives inside a data store's own tree, a path or a container (FDW-8979).</summary>
public interface IDataStoreItemLinkTargetKind : ITypeOption<int, DataStoreItemLinkTargetKindBase>
{
    /// <summary>Says whether a store holds the item of this kind with the durable Id.</summary>
    /// <param name="store">The store, read with its whole aggregate.</param>
    /// <param name="id">The path's or the container's durable Id.</param>
    /// <returns>True when the store's current tree holds it.</returns>
    bool Holds(IDataStoreImplementationConfiguration store, Guid id);
}
