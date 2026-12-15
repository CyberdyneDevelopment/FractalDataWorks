using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;

namespace Fdw.Services.Connections.Sql;

/// <summary>
/// Finds the container a statement means among the containers of the data store of the container it queries (FDW-8945): a container is identified in a store by its
/// path and its name, since the data makes a name unique within a path and not within the store (FDW-8880).
/// </summary>
/// <remarks>
/// The one lookup the union branches and the joins of every SQL translator share, so none of them picks the first of two containers that carry a name. A caller refuses
/// on the count it gets back, with <see cref="PathsHolding"/> in the message.
/// </remarks>
public static class StoreContainers
{
    /// <summary>Lists the containers of the anchor's data store that carry a name, in the path stated when one is.</summary>
    /// <param name="anchor">The container the statement queries; its data store is searched.</param>
    /// <param name="name">The container's name.</param>
    /// <param name="pathName">The name of the path the container is in; null states the name only, and every path is searched.</param>
    /// <returns>The containers found: none, one, or one for each path that holds the name.</returns>
    public static IReadOnlyList<IDataContainer> Held(IDataContainer anchor, string name, string? pathName) =>
        [.. anchor.Parent.Store.Paths
            .Where(path => pathName is null || string.Equals(path.Name, pathName, StringComparison.Ordinal))
            .SelectMany(path => path.Containers)
            .Where(container => string.Equals(container.Name, name, StringComparison.Ordinal))];

    /// <summary>Lists, for a refusal's message, the paths of the anchor's data store that hold a container of a name.</summary>
    /// <param name="anchor">The container the statement queries.</param>
    /// <param name="name">The container's name.</param>
    /// <returns>The path names, comma separated; empty when no path holds the name.</returns>
    public static string PathsHolding(IDataContainer anchor, string name) =>
        string.Join(", ", Held(anchor, name, null).Select(container => container.Parent.Name));
}
