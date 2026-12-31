using System.Collections.Generic;
using Fdw.Data.Abstractions;
using Fdw.Schema;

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
    /// Gets the datum types a query that names no columns returns, and no others; empty when not stated. Stated with
    /// <see cref="LeftOutDatumTypes"/>, or with a datum type that is not a <c>DatumTypes</c> member, the data gateway refuses the read.
    /// </summary>
    IReadOnlyList<IDatumType> ReturnedDatumTypes { get; }

    /// <summary>Gets the datum types left out of the default set; empty when not stated.</summary>
    IReadOnlyList<IDatumType> LeftOutDatumTypes { get; }
}
