using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Logging;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Services.Connections.Sql;

/// <summary>
/// The gathered join: the target's rows grouped by the join's key and joined as one row, its text put together in order.
/// </summary>
public abstract partial class SqlDataCommandTranslatorBase<TCommand>
{
    /// <summary>
    /// Refuses a query whose gathered joins this dialect cannot state: a join type other than Left or Inner, or a dialect with no ordered text aggregate.
    /// </summary>
    /// <param name="joins">The query's joins.</param>
    /// <param name="dialect">The dialect the statement is written in.</param>
    /// <param name="containerName">The queried container, for the message.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The refusal, or <see langword="null"/> when every gathered join can be stated.</returns>
    [ReturnsResultCodeRange(22038, 22039)]
    protected static IGenericMessage? GatheredRefusal(IReadOnlyList<IJoinExpression> joins, ISqlDialect dialect, string containerName, ILogger<SqlDataCommandTranslatorBase<TCommand>> logger)
    {
        foreach (var join in joins.Where(join => join.Gathered is not null))
        {
            var kind = StatedJoinType.Of(join.JoinType);
            if (!IsKeyword(kind.SqlKeyword, "LEFT JOIN") && !IsKeyword(kind.SqlKeyword, "INNER JOIN"))
                return QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.GatheredJoinTypeNotPerformed(logger, containerName, kind.Name);
            if (dialect is not IGatheringDialect)
                return QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.GatheredJoinNotSupported(logger, containerName, dialect.GetType().Name);
        }

        return null;
    }

    /// <summary>
    /// Writes one gathered join: a join to the target's rows that meet the gathered filter, grouped by the key fields, under the gathered alias.
    /// </summary>
    /// <param name="join">A join whose <see cref="IJoinExpression.Gathered"/> is stated and that <see cref="GatheredRefusal"/> accepts.</param>
    /// <param name="gathered">The join's gathered form.</param>
    /// <param name="related">What the statement reads besides its own table.</param>
    /// <param name="dialect">The dialect the statement is written in; it implements <see cref="IGatheringDialect"/>.</param>
    /// <param name="addParam">Receives each parameter of the gathered filter.</param>
    /// <param name="ordinal">The join's position in the query, which makes its parameter names its own.</param>
    /// <returns>The join clause.</returns>
    protected static string GatheredJoinClause(
        IJoinExpression join, IGatheredRows gathered, SqlRelatedTables related, ISqlDialect dialect, Action<string, object?> addParam, int ordinal)
    {
        var rows = gathered.Alias + "Rows";
        string Column(string name) => $"{dialect.QuoteIdentifier(rows)}.{dialect.QuoteIdentifier(name)}";
        var keys = join.JoinConditions.Select(condition => condition.RightField).Distinct(StringComparer.Ordinal).ToList();
        var order = Column(gathered.OrderField);

        var columns = keys.Select(key => $"{Column(key)} AS {dialect.QuoteIdentifier(key)}").Concat(
        [
            $"{((IGatheringDialect)dialect).GatheredText(Column(gathered.TextField), order)} AS {dialect.QuoteIdentifier(gathered.TextColumn)}",
            $"COUNT(*) AS {dialect.QuoteIdentifier(gathered.CountColumn)}",
            $"COUNT(DISTINCT {order}) AS {dialect.QuoteIdentifier(gathered.DistinctColumn)}",
            $"MIN({order}) AS {dialect.QuoteIdentifier(gathered.FirstColumn)}",
            $"MAX({order}) AS {dialect.QuoteIdentifier(gathered.LastColumn)}",
        ]);

        var statement = $"SELECT {string.Join(", ", columns)} FROM {related.TableOf(join.TargetContainerName)} AS {dialect.QuoteIdentifier(rows)}";
        if (gathered.Filter is { } filter)
        {
            var context = new SqlBuildContext(dialect, addParam, $"@g{ordinal}_", rows) { Related = related, RelatedAlias = rows };
            statement += $" WHERE {SqlWhereBuilder.BuildNode(filter, context)}";
        }

        statement += $" GROUP BY {string.Join(", ", keys.Select(Column))}";
        var leftTable = join.SourceContainerName is { } source ? source : related.OuterName;
        return $" {StatedJoinType.Of(join.JoinType).SqlKeyword} ({statement}) AS {dialect.QuoteIdentifier(gathered.Alias)} ON "
            + JoinKeys(join, leftTable, gathered.Alias, dialect);
    }

    /// <summary>The columns the query's gathered joins add to the selected columns, each under its own name; empty when no join is gathered.</summary>
    /// <param name="joins">The query's joins.</param>
    /// <param name="dialect">The dialect the statement is written in.</param>
    /// <returns>The columns, each preceded by a comma.</returns>
    protected static string GatheredColumns(IReadOnlyList<IJoinExpression> joins, ISqlDialect dialect)
        => string.Concat(joins
            .Select(join => join.Gathered)
            .OfType<IGatheredRows>()
            .SelectMany(gathered => new[]
            {
                (gathered.Alias, Column: gathered.TextColumn),
                (gathered.Alias, Column: gathered.CountColumn),
                (gathered.Alias, Column: gathered.DistinctColumn),
                (gathered.Alias, Column: gathered.FirstColumn),
                (gathered.Alias, Column: gathered.LastColumn),
            })
            .Select(selected => $", {dialect.QuoteIdentifier(selected.Alias)}.{dialect.QuoteIdentifier(selected.Column)} AS {dialect.QuoteIdentifier(selected.Column)}"));

    private static bool IsKeyword(string keyword, string expected) => string.Equals(keyword, expected, StringComparison.OrdinalIgnoreCase);

    // The identifiers of a gathered join that are not plain names, which a statement never holds.
    private static string? InvalidGatheredIdentifier(IGatheredRows gathered)
        => new[] { gathered.Alias, gathered.OrderField, gathered.TextField }.FirstOrDefault(name => !IsValidColumnName(name));
}
