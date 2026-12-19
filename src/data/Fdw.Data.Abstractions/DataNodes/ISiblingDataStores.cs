using System.Collections.Generic;

namespace Fdw.Data.Abstractions;

/// <summary>
/// A data store that can give the other data stores of its connection (FDW-9967).
/// </summary>
/// <remarks>
/// Several stores may divide one database between them, so what counts as local to a container is its connection and not its store. A translator that holds only an
/// <see cref="IDataContainer"/> asks <c>container.Parent.Store</c> for this.
/// </remarks>
public interface ISiblingDataStores
{
    /// <summary>
    /// Gets the other configured data stores with this store's <see cref="IDataStore.ConnectionId"/> that were read for this tree: for a tree built for one command,
    /// those that hold a container the command reads. Empty for a store with no other on its connection, and for one that states no connection.
    /// </summary>
    IReadOnlyList<IDataStore> Siblings { get; }
}
