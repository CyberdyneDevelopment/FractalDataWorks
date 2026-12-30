using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Connections.Sql;

/// <summary>
/// Finds the container a statement means among the containers of the data stores of the connection of the container it queries (FDW-8945, FDW-9967): a container is
/// identified in a store by its path and its name, since the data makes a name unique within a path and not within the store (FDW-8880), and several stores of one
/// connection may hold the same table.
/// </summary>
/// <remarks>
/// The one lookup the union branches, the joins and the related rows of every SQL translator share, so none of them picks the first of two containers that carry a name.
/// The queried container's own store is searched first, then the other stores of its connection (<see cref="ISiblingDataStores"/>); a table two stores hold is one
/// match, the own store's. A caller refuses on the count it gets back, with <see cref="PathsHolding"/> in the message.
/// </remarks>
public static class StoreContainers
{
    /// <summary>Lists the containers of the anchor's connection that carry a name, in the path stated when one is.</summary>
    /// <param name="anchor">The container the statement queries; its data store is searched first, then the other stores of its connection.</param>
    /// <param name="name">The container's name.</param>
    /// <param name="pathName">
    /// The name of the path the container is in; null states the name only, and every path is searched. A path name the anchor's own store holds the container under
    /// is answered by that store alone.
    /// </param>
    /// <returns>The tables found: none, one, or one for each different table that carries the name.</returns>
    public static IReadOnlyList<IDataContainer> Held(IDataContainer anchor, string name, string? pathName)
    {
        var own = InStore(anchor.Parent.Store, name, pathName);
        if (anchor.Parent.Store is not ISiblingDataStores connected || (pathName is not null && own.Count > 0))
            return own;

        foreach (var candidate in connected.Siblings.SelectMany(store => InStore(store, name, pathName)))
        {
            if (!own.Exists(kept => SameTable(kept, candidate)))
                own.Add(candidate);
        }

        return own;
    }

    /// <summary>Lists, for a refusal's message, the paths that hold a container of a name, with their data stores when more than the anchor's own holds it.</summary>
    /// <param name="anchor">The container the statement queries.</param>
    /// <param name="name">The container's name.</param>
    /// <returns>The paths, comma separated; empty when no path holds the name.</returns>
    public static string PathsHolding(IDataContainer anchor, string name) => Listed(anchor, Held(anchor, name, null));

    /// <summary>Lists the paths of containers for a refusal's message: by path name alone when all are in the anchor's data store, else each with its data store.</summary>
    /// <param name="anchor">The container the statement queries.</param>
    /// <param name="held">The containers to list.</param>
    /// <returns>The paths, comma separated; empty for no containers.</returns>
    public static string Listed(IDataContainer anchor, IReadOnlyList<IDataContainer> held) =>
        string.Join(", ", anchor.Parent.Store is ISiblingDataStores connected && held.Any(container => connected.Siblings.Contains(container.Parent.Store))
            ? held.Select(container => $"{container.Parent.Name} (data store {container.Parent.Store.Name})")
            : held.Select(container => container.Parent.Name));

    private static List<IDataContainer> InStore(IDataStore store, string name, string? pathName) =>
        [.. store.Paths
            .Where(path => pathName is null || string.Equals(path.Name, pathName, StringComparison.Ordinal))
            .SelectMany(path => path.Containers)
            .Where(container => string.Equals(container.Name, name, StringComparison.Ordinal))];

    // Two containers are one table when the database, schema and object their paths state are the same; a container that is not in a database is told by its path's name.
    private static bool SameTable(IDataContainer kept, IDataContainer candidate) =>
        kept.Path is IDatabasePath first && candidate.Path is IDatabasePath second
            ? string.Equals(first.Database, second.Database, StringComparison.Ordinal)
                && string.Equals(first.Schema, second.Schema, StringComparison.Ordinal)
                && string.Equals(first.ObjectName, second.ObjectName, StringComparison.Ordinal)
            : string.Equals(kept.Parent.Name, candidate.Parent.Name, StringComparison.Ordinal);
}
