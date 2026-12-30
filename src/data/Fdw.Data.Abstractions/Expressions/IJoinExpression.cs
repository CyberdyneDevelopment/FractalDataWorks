using System.Collections.Generic;

namespace Fdw.Data.Abstractions;

/// <summary>
/// Interface for join expressions (JOIN clause representation).
/// </summary>
/// <remarks>
/// Represents joins to other containers/tables.
/// Translators convert this to SQL JOINs, nested queries, etc.
/// Note: Full join support will be implemented in future phases.
/// </remarks>
public interface IJoinExpression
{
    /// <summary>
    /// Gets the target container name to join with.
    /// </summary>
    /// <value>The name of the container to join (table, collection, etc.).</value>
    string TargetContainerName { get; }

    /// <summary>
    /// Gets the name of the path the target container is in, or <see langword="null"/> when the join states the container's name only (FDW-8945).
    /// </summary>
    /// <remarks>
    /// A container is identified in a store by its path and its name; the data makes a name unique within a path, not within the store (FDW-8880). A join that
    /// states no path reads the one container the name finds, and is refused, with the paths that hold it, when more than one does. A connection that cannot read
    /// a container in the path stated refuses the join; it never reads another.
    /// </remarks>
    string? TargetPathName { get; }

    /// <summary>
    /// Gets the join type (INNER, LEFT, RIGHT, FULL).
    /// </summary>
    /// <value>The join type as a string.</value>
    string JoinType { get; }

    /// <summary>
    /// Gets the join conditions.
    /// </summary>
    /// <value>
    /// A collection of join conditions.
    /// Example: [{ "Customers.Id", "Orders.CustomerId" }]
    /// </value>
    IReadOnlyList<(string LeftField, string RightField)> JoinConditions { get; }

    /// <summary>
    /// Gets the container the left side of each condition belongs to, or <see langword="null"/> when it
    /// is the queried (primary) container.
    /// </summary>
    /// <remarks>
    /// Names an earlier join's target when a join continues from it: a child row reaches an
    /// implementation row, and the implementation row reaches its domain row.
    /// </remarks>
    string? SourceContainerName { get; }

    /// <summary>
    /// Gets how the target's rows are gathered into one row for each key value before they are joined, or <see langword="null"/> when the join joins the target's rows as
    /// they are.
    /// </summary>
    IGatheredRows? Gathered { get; }
}
