using Fdw.Collections;
using Fdw.Services.Connections;

namespace Fdw.Services.Data;

/// <summary>Base class for the kinds of link target that live inside a data store's tree (FDW-8979).</summary>
public abstract class DataStoreItemLinkTargetKindBase : TypeOptionBase<DataStoreItemLinkTargetKindBase>, IDataStoreItemLinkTargetKind
{
    /// <summary>Initializes a new instance of the <see cref="DataStoreItemLinkTargetKindBase"/> class.</summary>
    /// <param name="name">The kind name, which a link states as its target kind.</param>
    protected DataStoreItemLinkTargetKindBase(string name)
        : base(name)
    {
    }

    /// <inheritdoc />
    public abstract bool Holds(IDataStoreImplementationConfiguration store, Guid id);
}
