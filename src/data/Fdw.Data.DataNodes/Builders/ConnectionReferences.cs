using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Connections;

namespace Fdw.Services.Data.Builders;

/// <summary>
/// Finds the container a foreign key references among the data stores of one connection (FDW-9967): by the id of the key it references, in the key's own store first,
/// then the store being built, then the other stores of the connection.
/// </summary>
/// <param name="own">The store being built.</param>
/// <param name="siblings">The other stores of its connection that were read for the build.</param>
internal sealed class ConnectionReferences(StoreInBuild own, IReadOnlyList<StoreInBuild> siblings)
{
    /// <summary>Gets the store being built.</summary>
    public StoreInBuild Own { get; } = own;

    /// <summary>Gets the other stores of its connection that were read for the build.</summary>
    public IReadOnlyList<StoreInBuild> Siblings { get; } = siblings;

    /// <summary>Finds the container that holds the key a foreign key references.</summary>
    /// <param name="key">The foreign key's configuration.</param>
    /// <param name="home">The store that holds the foreign key.</param>
    /// <returns>The container that holds the key the foreign key's <c>ReferencedKeyId</c> states, looked for in the home store, then the store being built, then the other stores; none when no store holds the key (FDW-9984).</returns>
    public ReferenceMatch? Match(DataContainerKeyConfiguration key, StoreInBuild home)
    {
        List<StoreInBuild> order = [home, .. Siblings.Prepend(Own).Where(store => !ReferenceEquals(store, home))];
        foreach (var store in order)
        {
            if (store.References.KeyOwner(key) is { } owner)
                return new ReferenceMatch(store, owner);
        }

        return null;
    }
}
