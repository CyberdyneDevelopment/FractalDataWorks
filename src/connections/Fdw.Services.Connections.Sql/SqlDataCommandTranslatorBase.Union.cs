using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Logging;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Services.Connections.Sql;

// What every SQL translator shares about a query that stacks containers' rows (FDW-6946): one UNION ALL statement, written the same way by
// every SQL kind, the filter, order and page applied to the stacked rows by the branches' aliases.
public abstract partial class SqlDataCommandTranslatorBase<TCommand>
{
    /// <summary>
    /// Writes a query that stacks rows (FDW-6946): <c>SELECT</c> the aliases <c>FROM (</c> the query's own projection over its own container
    /// <c>UNION ALL</c> each branch <c>) AS u</c>, then the filter, order and page on the aliases.
    /// </summary>
    /// <param name="query">A query whose <see cref="IQueryCommand.Unions"/> is not empty.</param>
    /// <param name="container">The query's own container: the first branch.</param>
    /// <param name="dialect">The SQL dialect for quoting and the paging clause.</param>
    /// <param name="addParam">Adds a filter parameter to the command, by its name without the prefix.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>
    /// The statement, or the refusal: <c>UnionWithJoinsOrGrouping</c>, <c>UnionIdentifierInvalid</c> for a name that is not a plain one,
    /// <c>UnionContainerNotDeclaredOnce</c>, <c>UnionBranchesDoNotFit</c> for a branch whose aliases are not the first branch's, in order, and
    /// <c>UnionPagedWithoutOrder</c>.
    /// </returns>
    /// <remarks>
    /// Every identifier is checked before any is written (SQL injection prevention); every value is a parameter. Rows are kept whole, none
    /// removed as a duplicate. A filter on the stacked rows is the same as the filter on each branch, and the order and page can only be the
    /// stacked rows', so all three are written once, outside.
    /// </remarks>
    protected static (IGenericMessage? Refusal, string Sql) BuildUnionStatement(
        IQueryCommand query, IDataContainer container, ISqlDialect dialect, Action<string, object?> addParam, ILogger<SqlDataCommandTranslatorBase<TCommand>> logger)
    {
        if (query.Joins.Count > 0 || query.Aggregation is not null)
            return (QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.UnionWithJoinsOrGrouping(logger, container.Name, query.Joins.Count, query.Aggregation is not null), string.Empty);

        IReadOnlyList<ProjectionField> first = query.Projection?.Fields is { } projected ? projected : [];
        // The first branch is the query's own container, in its own path; each other branch states the path it states, or none (FDW-8945).
        var branches = new List<UnionSide> { new(container.Name, container.Parent.Name, first) };
        branches.AddRange(query.Unions.Select(branch => new UnionSide(branch.ContainerName, branch.PathName, branch.Fields)));

        if (UnionRefusal(branches, container, logger) is { } refusal)
            return (refusal, string.Empty);

        if (query.Paging is not null && query.Ordering?.OrderedFields is not { Count: > 0 })
            return (QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.UnionPagedWithoutOrder(logger, container.Name), string.Empty);

        return (null, StackedSql(query, container, dialect, addParam, branches));
    }

    // The statement of branches UnionRefusal accepted: the first branch's aliases selected from the stacked branches, then the filter, order and
    // page on those aliases (FDW-6946; split out of BuildUnionStatement for FDW007, r220).
    private static string StackedSql(
        IQueryCommand query,
        IDataContainer container,
        ISqlDialect dialect,
        Action<string, object?> addParam,
        List<UnionSide> branches)
    {
        var sql = new StringBuilder("SELECT ");
        sql.Append(string.Join(", ", branches[0].Fields.Select(field => dialect.QuoteIdentifier(field.Alias!))));
        sql.Append(" FROM (");
        for (var index = 0; index < branches.Count; index++)
        {
            if (index > 0)
                sql.Append(" UNION ALL ");
            sql.Append("SELECT ");
            sql.Append(string.Join(", ", branches[index].Fields.Select(field =>
                $"{dialect.QuoteIdentifier(field.PropertyName)} AS {dialect.QuoteIdentifier(field.Alias!)}")));
            sql.Append(" FROM ");
            sql.Append(UnionTable(container, branches[index], dialect));
        }

        sql.Append(") AS ");
        sql.Append(dialect.QuoteIdentifier("u"));

        if (query.Filter?.Root is not null)
            sql.Append(" WHERE ").Append(BuildWhereClause(query.Filter, dialect, addParam));

        if (query.Ordering?.OrderedFields is { Count: > 0 })
        {
            sql.Append(" ORDER BY ").Append(BuildOrderByClause(query.Ordering, dialect));
            if (query.Paging is not null)
                sql.Append(' ').Append(dialect.BuildPagingClause(query.Paging));
        }

        return sql.ToString();
    }

    // The first refusal of the branches' names or columns, or null: every name a plain one, every container declared once in the query
    // container's store, and every branch giving the first branch's aliases in its order.
    [ReturnsResultCodes(22041)]
    [ReturnsResultCodeRange(22033, 22035)]
    private static IGenericMessage? UnionRefusal(List<UnionSide> branches, IDataContainer container, ILogger<SqlDataCommandTranslatorBase<TCommand>> logger)
    {
        var expected = string.Join(", ", branches[0].Fields.Select(field => field.Alias));
        foreach (var (name, pathName, fields) in branches)
        {
            var invalid = !IsValidColumnName(name) ? name
                : fields.SelectMany(field => new[] { field.PropertyName, field.Alias ?? string.Empty }).FirstOrDefault(identifier => !IsValidColumnName(identifier));
            if (invalid is not null)
                return QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.UnionIdentifierInvalid(logger, container.Name, invalid);

            if (UnionContainerRefusal(container, name, pathName, logger) is { } unheld)
                return unheld;

            var columns = string.Join(", ", fields.Select(field => field.Alias));
            if (fields.Count == 0 || !string.Equals(columns, expected, StringComparison.Ordinal))
                return QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.UnionBranchesDoNotFit(logger, container.Name, name, columns, expected);
        }

        return null;
    }

    // The refusal of a branch whose container the store does not hold exactly once in the path it states (FDW-8880, FDW-8945), or null: a stated path that holds none
    // is told apart from a name that no path, or several paths, hold.
    [ReturnsResultCodes(22035, 22041)]
    private static IGenericMessage? UnionContainerRefusal(IDataContainer container, string name, string? pathName, ILogger<SqlDataCommandTranslatorBase<TCommand>> logger)
    {
        var declared = StoreContainers.Held(container, name, pathName);
        if (declared.Count == 1)
            return null;

        return pathName is not null && declared.Count == 0
            ? QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.UnionContainerNotInPath(logger, container.Name, name, pathName, StoreContainers.PathsHolding(container, name))
            : QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.UnionContainerNotDeclaredOnce(logger, container.Name, name, declared.Count, StoreContainers.PathsHolding(container, name));
    }

    // One side of a union: the container's name, the path it states (null states the name only), and its columns.
    private sealed record UnionSide(string Container, string? Path, IReadOnlyList<ProjectionField> Fields);

    // A branch's table, qualified as its own path states it: database and schema where the dialect has them, else the bare name.
    private static string UnionTable(IDataContainer container, UnionSide side, ISqlDialect dialect)
    {
        var quoted = dialect.QuoteIdentifier(side.Container);
        if (StoreContainers.Held(container, side.Container, side.Path)[0].Path is not IDatabasePath path || !dialect.SupportsSchemaNamespace || string.IsNullOrEmpty(path.Schema))
            return quoted;

        var schemaQualified = $"{dialect.QuoteIdentifier(path.Schema)}.{quoted}";
        return string.IsNullOrEmpty(path.Database) ? schemaQualified : $"{dialect.QuoteIdentifier(path.Database)}.{schemaQualified}";
    }
}
