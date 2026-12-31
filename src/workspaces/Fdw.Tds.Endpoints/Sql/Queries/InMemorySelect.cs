using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Protocols.Tds;
using Fdw.Results;
using Fdw.Tds.Endpoints.Sql.Catalog;
using Fdw.Tds.Endpoints.Sql.Expressions;
using Fdw.Tds.Endpoints.Sql.Functions;
using Fdw.Tds.Endpoints.Sql.Rows;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Fdw.Tds.Endpoints.Sql.Queries;

/// <summary>
/// Runs queries whose rows are already in memory: the system catalog, a SELECT with no FROM, and every
/// subquery.
/// </summary>
/// <remarks>
/// <para>
/// FROM may join catalog views — INNER and LEFT OUTER joins, comma and CROSS joins, derived tables — which is
/// how SSMS and the drivers read the catalog. A data set's table inside a join or a subquery is refused with
/// error 40517: its rows come from a store, one query at a time, and are read only by the top-level SELECT.
/// </para>
/// </remarks>
public static class InMemorySelect
{
    /// <summary>Runs a query whose sources are in memory.</summary>
    /// <param name="query">The query as parsed.</param>
    /// <param name="outer">The scope it runs in.</param>
    /// <returns>The result, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<SqlSelectOutput> Run(QuerySpecification query, SqlScope outer)
    {
        var source = Source(query.FromClause, outer);
        return !source.HasSucceeded(out var sourceValue)
            ? source.PassUp<SqlSelectOutput>()
            : SqlProjection.Project(query, sourceValue!, outer, ProjectionSteps.All);
    }

    /// <summary>Runs a subquery and answers its rows.</summary>
    /// <param name="query">The subquery as parsed.</param>
    /// <param name="outer">The enclosing query's scope.</param>
    /// <returns>The rows, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<SqlRowSet> Rows(QueryExpression query, SqlScope outer)
    {
        if (query is not QuerySpecification specification)
            return SqlRefusal.Refuse<SqlRowSet>(SqlServerErrors.NotSupported(SqlText.Of(query), query.StartLine), outer.Context.Logger);

        var output = Run(specification, outer);
        if (!output.HasSucceeded(out var outputValue))
            return output.PassUp<SqlRowSet>();

        var columns = outputValue!.Columns.Select(c => new SqlBoundColumn(string.Empty, string.Empty, c.Name, c.Declared, c.IsNullable)).ToList();
        return Result<SqlRowSet>.Succeeded(new SqlRowSet(columns, outputValue.Rows));
    }

    /// <summary>Runs a subquery that must answer one column, and answers its values.</summary>
    /// <param name="query">The subquery as parsed.</param>
    /// <param name="outer">The enclosing query's scope.</param>
    /// <returns>The values, or error 116 for a subquery of more than one column.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<IReadOnlyList<object?>> Column(QueryExpression query, SqlScope outer)
    {
        var rows = Rows(query, outer);
        if (!rows.HasSucceeded(out var rowsValue))
            return rows.PassUp<IReadOnlyList<object?>>();

        if (rowsValue!.Columns.Count != 1)
        {
            return SqlRefusal.Refuse<IReadOnlyList<object?>>(new SqlServerMessage(116, 1, 16,
                "Only one expression can be specified in the select list when the subquery is not introduced with EXISTS.", query.StartLine), outer.Context.Logger);
        }

        return Result<IReadOnlyList<object?>>.Succeeded(rowsValue.Rows.Select(r => r[0]).ToList());
    }

    /// <summary>Runs a scalar subquery: NULL for no row, its value for one, error 512 for more.</summary>
    /// <param name="subquery">The subquery as parsed.</param>
    /// <param name="outer">The enclosing query's scope.</param>
    /// <returns>The value, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<object?> Scalar(ScalarSubquery subquery, SqlScope outer)
    {
        var values = Column(subquery.QueryExpression, outer);
        if (!values.HasSucceeded(out var valuesValue))
            return values.PassUp<object?>();

        if (valuesValue!.Count == 0)
            return Result<object?>.NoValue();

        if (valuesValue.Count == 1)
            return (valuesValue[0]) is { } found ? Result<object?>.Succeeded(found) : Result<object?>.NoValue();

        return SqlRefusal.Refuse<object?>(new SqlServerMessage(512, 1, 16,
            "Subquery returned more than 1 value. This is not permitted when the subquery follows =, !=, <, <= , >, >= or when the subquery is used as an expression.",
            subquery.StartLine), outer.Context.Logger);
    }

    /// <summary>Reads a FROM clause whose sources are all in memory.</summary>
    /// <param name="from">The clause, or null for a SELECT without one.</param>
    /// <param name="outer">The scope it runs in.</param>
    /// <returns>The rows, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<SqlRowSet> Source(FromClause? from, SqlScope outer)
    {
        if (from is null || from.TableReferences.Count == 0)
            return Result<SqlRowSet>.Succeeded(SqlRowSet.SingleEmptyRow());

        var joined = Reference(from.TableReferences[0], outer);
        foreach (var next in from.TableReferences.Skip(1))
        {
            if (!joined.HasSucceeded(out var joinedRows))
                return joined;

            var right = Reference(next, outer);
            if (!right.HasSucceeded(out var rightValue))
                return right;

            joined = Result<SqlRowSet>.Succeeded(SqlRowSet.Join(joinedRows!, rightValue!, keep: null, leftOuter: false));
        }

        return joined;
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result<SqlRowSet> Reference(TableReference reference, SqlScope outer)
    {
        var handler = reference is { } known ? TableReferenceHandlers.ByName(known.GetType().Name) : TableReferenceHandlers.NotFound;
        return ReferenceEquals(handler, TableReferenceHandlers.NotFound)
            ? Unsupported(reference, outer)
            : handler.Read(reference, outer);
    }

    // A source this endpoint does not read in memory is a statement SQL Server does not support here.
    [ReturnsResultCodes(20001)]
    internal static Result<SqlRowSet> Unsupported(TableReference reference, SqlScope outer)
        => SqlRefusal.Refuse<SqlRowSet>(SqlServerErrors.NotSupported(SqlText.Of(reference), reference.StartLine), outer.Context.Logger);

    [ReturnsResultCodes(20001)]
    internal static Result<SqlRowSet> Named(NamedTableReference named, SqlScope outer)
    {
        var name = named.SchemaObject;
        var schema = name.SchemaIdentifier?.Value;
        var context = outer.Context;

        if (schema is null || !CatalogViews.IsCatalogSchema(schema) || !Databases.IsKnown(name.DatabaseIdentifier?.Value, context))
            return NotInMemory(named, outer);

        if (!CatalogViews.TryFind(schema, name.BaseIdentifier.Value, out var view))
            return SqlRefusal.Refuse<SqlRowSet>(SqlServerErrors.InvalidObjectName(SqlText.Of(name), named.StartLine), context.Logger);

        if (context.LoadedCatalog is not { } catalog)
        {
            return SqlRefusal.Refuse<SqlRowSet>(new SqlServerMessage(50000, 1, 16,
                "The catalog was not read before a statement that reads it.", named.StartLine), context.Logger);
        }

        var qualifier = named.Alias?.Value is { } alias ? alias : name.BaseIdentifier.Value;
        return Result<SqlRowSet>.Succeeded(CatalogViews.Read(view, qualifier, context, catalog));
    }

    // A table that is not a catalog view is a data set's, or does not exist.
    [ReturnsResultCodes(20001)]
    private static Result<SqlRowSet> NotInMemory(NamedTableReference named, SqlScope outer)
        => SqlRefusal.Refuse<SqlRowSet>(
            SqlServerErrors.NotSupported($"{SqlText.Of(named.SchemaObject)} in a join or subquery", named.StartLine), outer.Context.Logger);

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result<SqlRowSet> Qualified(QualifiedJoin join, SqlScope outer)
    {
        var type = join.QualifiedJoinType;
        if (type is not (QualifiedJoinType.Inner or QualifiedJoinType.LeftOuter))
            return SqlRefusal.Refuse<SqlRowSet>(SqlServerErrors.NotSupported($"{type} JOIN", join.StartLine), outer.Context.Logger);

        var left = Reference(join.FirstTableReference, outer);
        if (!left.HasSucceeded(out var leftValue))
            return left;

        var right = Reference(join.SecondTableReference, outer);
        if (!right.HasSucceeded(out var rightValue))
            return right;

        var columns = leftValue!.Columns.Concat(rightValue!.Columns).ToList();
        var scope = outer.Enclose(columns);
        var failure = Result.Succeeded();
        var joined = SqlRowSet.Join(leftValue, rightValue, row =>
        {
            var holds = SqlPredicates.Evaluate(join.SearchCondition, scope.Nest(row));
            if (holds.HasSucceeded(out var holdsValue))
                return holdsValue == true;

            // The first failure is the join's answer; the rows after it are not kept.
            if (failure.IsSuccess)
                failure = holds.WithoutValue();

            return false;
        }, leftOuter: type == QualifiedJoinType.LeftOuter);

        return failure.IsSuccess ? Result<SqlRowSet>.Succeeded(joined) : failure.PassUp<SqlRowSet>();
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result<SqlRowSet> Cross(UnqualifiedJoin cross, SqlScope outer)
    {
        var left = Reference(cross.FirstTableReference, outer);
        if (!left.HasSucceeded(out var leftValue))
            return left;

        var right = Reference(cross.SecondTableReference, outer);
        return !right.HasSucceeded(out var rightValue) ? right : Result<SqlRowSet>.Succeeded(SqlRowSet.Join(leftValue!, rightValue!, keep: null, leftOuter: false));
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result<SqlRowSet> Derived(QueryDerivedTable derived, SqlScope outer)
    {
        var rows = Rows(derived.QueryExpression, outer);
        if (!rows.HasSucceeded(out var rowsValue))
            return rows;

        var alias = derived.Alias?.Value is { } name ? name : string.Empty;
        var columns = rowsValue!.Columns.Select(c => new SqlBoundColumn(alias, string.Empty, c.Name, c.Type, c.IsNullable)).ToList();
        return Result<SqlRowSet>.Succeeded(new SqlRowSet(columns, rowsValue.Rows));
    }
}
