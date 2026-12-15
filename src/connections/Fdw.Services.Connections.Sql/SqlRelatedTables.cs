using System;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Data.DataStores.Abstractions;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Connections.Sql;

/// <summary>
/// What a statement over one container needs to read another container of the same data store, for a related rows condition or a gathered join.
/// </summary>
public sealed class SqlRelatedTables
{
    private readonly IDataContainer _primary;

    /// <summary>Initializes a new instance of the <see cref="SqlRelatedTables"/> class.</summary>
    /// <param name="primary">The container the statement queries.</param>
    /// <param name="path">That container's database path.</param>
    public SqlRelatedTables(IDataContainer primary, IDatabasePath path)
    {
        _primary = primary;
        OuterName = path.ObjectName;
    }

    private SqlRelatedTables(IDataContainer primary, string outerName)
    {
        _primary = primary;
        OuterName = outerName;
    }

    /// <summary>Gets the name a condition refers to the table it is written inside by: the queried table, or the alias of the related rows it is within.</summary>
    public string OuterName { get; }

    // The same data store's tables, for the conditions written inside the related rows read under an alias.
    internal SqlRelatedTables Within(string alias) => new(_primary, alias);

    /// <summary>Gets the quoted, qualified table of another container of the queried container's data store.</summary>
    /// <param name="containerName">The container name.</param>
    /// <returns>The table name as the statement writes it.</returns>
    /// <exception cref="ArgumentException">
    /// The data store declares the container other than exactly once, or not in a database path: the translation refuses the query.
    /// </exception>
    public string TableOf(string containerName)
    {
        var store = _primary.Parent.Store;
        var matches = store.Paths
            .SelectMany(path => path.Containers)
            .Where(container => string.Equals(container.Name, containerName, StringComparison.Ordinal))
            .ToList();
        if (matches.Count != 1)
        {
            throw new ArgumentException(
                $"The related container '{containerName}' is declared {matches.Count} times in data store '{store.Name}'; it must be declared exactly once.",
                nameof(containerName));
        }

        return matches[0].Path is IDatabasePath related
            ? SqlNames.QualifiedTable(related)
            : throw new ArgumentException($"The related container '{containerName}' is not in a database path.", nameof(containerName));
    }
}
