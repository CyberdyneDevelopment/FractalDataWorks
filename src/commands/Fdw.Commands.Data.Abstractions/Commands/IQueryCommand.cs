using System.Collections.Generic;
using Fdw.Data.Abstractions;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>
/// Interface for query commands that support filtering, projection, ordering, paging, and aggregation.
/// Provides strongly-typed access to query properties without reflection.
/// </summary>
/// <remarks>
/// Implemented by QueryCommand to enable translators to access
/// query properties (Filter, Projection, etc.) without using reflection.
/// </remarks>
public interface IQueryCommand : IDataCommand
{
    /// <summary>
    /// Gets the filter expression (WHERE clause).
    /// </summary>
    IFilterExpression? Filter { get; }

    /// <summary>
    /// Gets the projection expression (SELECT clause).
    /// </summary>
    IProjectionExpression? Projection { get; }

    /// <summary>
    /// Gets the ordering expression (ORDER BY clause).
    /// </summary>
    IOrderingExpression? Ordering { get; }

    /// <summary>
    /// Gets the paging expression (SKIP/TAKE).
    /// </summary>
    IPagingExpression? Paging { get; }

    /// <summary>
    /// Gets the aggregation expression (GROUP BY).
    /// </summary>
    IAggregationExpression? Aggregation { get; }

    /// <summary>
    /// Gets the join expressions (JOIN clauses).
    /// </summary>
    IReadOnlyList<IJoinExpression> Joins { get; }

    /// <summary>
    /// Gets the containers whose rows the query stacks under its own as <c>UNION ALL</c> branches (FDW-6946); empty for a query that stacks
    /// nothing. The query's own projection over its own container is the first branch, and the filter, ordering and paging apply to the
    /// stacked rows by the branches' aliases.
    /// </summary>
    IReadOnlyList<IUnionBranch> Unions { get; }

    /// <summary>
    /// Gets a value indicating whether the rows are read to be written over (the current rows a configuration save closes), so a
    /// container that has nothing stored yet holds no rows. A read for any other purpose of a container with nothing stored is
    /// refused by a kind that stores nothing until the first write, such as a file.
    /// </summary>
    bool ReadsForWrite { get; }

    /// <summary>
    /// Gets a value indicating whether the query claims the rows it reads (FDW-9487): it reads them under an update lock that is held until
    /// the unit of work it runs in ends, and finds them by an index seek, never by a scan. A second claim of the same rows waits until the
    /// first unit ends and then reads what that unit committed. A write that claims its member's row before it writes any of the member's
    /// rows cannot deadlock with another write of the same member. A connection kind honours a claim by its query (SQL Server, PostgreSQL)
    /// or by a unit of work that holds the whole store until it ends (a file store, whose units cannot overlap); a kind that can do neither
    /// refuses it (SQLite, OData, REST, HTTP). The cache never answers a claim. A claim sent to a gateway outside a unit of work is refused there
    /// (DATAABSTRACTIONS-62042), since nothing would be held past the statement.
    /// </summary>
    bool ClaimsRows { get; }

    /// <summary>
    /// Gets whether a query that names no columns also returns the container's Metadata columns (who
    /// created or changed a row and when, its tenant). Off by default: a read returns the detail (FDW-988).
    /// </summary>
    bool IncludeMetadata { get; }

    /// <summary>
    /// Gets whether a query that names no columns also returns the container's Descriptive columns.
    /// Off by default (FDW-988).
    /// </summary>
    bool IncludeDescriptions { get; }

    /// <summary>
    /// Gets whether a query that names no columns also returns the container's DbKey columns (RowId and
    /// the <c>*RowId</c> columns). Only server-side reads set it -- a configuration read that joins or
    /// re-versions a row needs its physical key; no response ever shows one (FDW-988).
    /// </summary>
    bool IncludeKeys { get; }

    /// <summary>
    /// Gets whether a query that names no columns also returns the container's Privileged columns (the tenant). Asking for metadata never
    /// returns them. The data gateway admits a query that states it only for a caller that holds the permission its PrivilegedReadPermission
    /// option names, and refuses it otherwise (FDW-8718).
    /// </summary>
    bool IncludePrivileged { get; }
}
