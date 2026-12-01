using System.Collections.Generic;

namespace Fdw.Data.Abstractions;

/// <summary>
/// A filter node that holds for a row when a row of another container relates to it and meets a filter, or, negated, when no such row exists.
/// </summary>
/// <remarks>
/// A row is counted once however many related rows meet the filter, so a query that holds this node pages and counts its own rows. A database translator renders it as an
/// existence test; a connection that cannot read another container for it refuses the query.
/// </remarks>
public interface IRelatedRowsFilter : IFilterNode
{
    /// <summary>Gets the container whose rows are looked for.</summary>
    string TargetContainerName { get; }

    /// <summary>
    /// Gets the fields a related row matches on: each left field belongs to the row being filtered and each right field to the related row. There is at least one.
    /// </summary>
    IReadOnlyList<(string LeftField, string RightField)> KeyConditions { get; }

    /// <summary>
    /// Gets the filter a related row must also meet, over the related container's fields, or <see langword="null"/> when relating is enough. It can hold a further related
    /// rows node, whose left fields belong to this node's related row.
    /// </summary>
    IFilterNode? TargetFilter { get; }

    /// <summary>Gets whether the node holds when no related row meets the filter, in place of when one does.</summary>
    bool Negated { get; }
}
