using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Fdw.Results;
using Fdw.Tds.Endpoints.Sql.Expressions;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Fdw.Tds.Endpoints.Sql.Queries;

/// <summary>
/// Translates a WHERE clause into the filter tree a data set's store runs, so rows are filtered where they
/// live and row-level security narrows them as the caller.
/// </summary>
/// <remarks>
/// <para>
/// What translates: AND and OR; a column compared with a value; IS [NOT] NULL; IN with a list of values;
/// LIKE with % only at the start, the end or both; BETWEEN and NOT BETWEEN. A value is anything that reads no
/// column — a literal, a variable, a parameter, GETDATE() — evaluated before the query runs.
/// </para>
/// <para>
/// Anything else is refused with error 40517 naming the condition, never filtered after the rows are read:
/// a condition that cannot reach the store would otherwise read every row of the table to answer a query
/// that looks selective.
/// </para>
/// </remarks>
internal static class PushdownFilter
{
    private static readonly Dictionary<string, (string Operator, string Flipped)> Comparisons = new(StringComparer.Ordinal)
    {
        ["Equals"] = ("Equal", "Equal"),
        ["NotEqualToBrackets"] = ("NotEqual", "NotEqual"),
        ["NotEqualToExclamation"] = ("NotEqual", "NotEqual"),
        ["GreaterThan"] = ("GreaterThan", "LessThan"),
        ["LessThan"] = ("LessThan", "GreaterThan"),
        ["GreaterThanOrEqualTo"] = ("GreaterThanOrEqual", "LessThanOrEqual"),
        ["LessThanOrEqualTo"] = ("LessThanOrEqual", "GreaterThanOrEqual"),
        ["NotLessThan"] = ("GreaterThanOrEqual", "LessThanOrEqual"),
        ["NotGreaterThan"] = ("LessThanOrEqual", "GreaterThanOrEqual"),
    };

    /// <summary>Translates a search condition.</summary>
    /// <param name="condition">The condition as parsed.</param>
    /// <param name="table">The table it filters.</param>
    /// <param name="qualifier">The alias or name the query qualifies the table's columns by.</param>
    /// <param name="scope">The scope its values are evaluated in.</param>
    /// <returns>The filter tree, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<QueryFilterNode> Translate(BooleanExpression condition, SqlTable table, string qualifier, SqlScope scope)
    {
        var handler = condition is { } known ? PushdownConditionHandlers.ByName(known.GetType().Name) : PushdownConditionHandlers.NotFound;
        return ReferenceEquals(handler, PushdownConditionHandlers.NotFound)
            ? Refused(condition, scope)
            : handler.Translate(condition, table, qualifier, scope);
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result<QueryFilterNode> Logical(BooleanBinaryExpression logical, SqlTable table, string qualifier, SqlScope scope)
    {
        var left = Translate(logical.FirstExpression, table, qualifier, scope);
        if (!left.HasSucceeded(out var leftValue))
            return left;

        var right = Translate(logical.SecondExpression, table, qualifier, scope);
        if (!right.HasSucceeded(out var rightValue))
            return right;

        return Ok(new QueryFilterNode { Logic = logical.BinaryExpressionType.ToString(), Nodes = [leftValue, rightValue] });
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result<QueryFilterNode> Comparison(BooleanComparisonExpression comparison, SqlTable table, string qualifier, SqlScope scope)
    {
        if (!Comparisons.TryGetValue(comparison.ComparisonType.ToString(), out var ops))
            return Refused(comparison, scope);

        var columnFirst = comparison.FirstExpression is ColumnReferenceExpression;
        var (columnSide, valueSide) = columnFirst
            ? (comparison.FirstExpression, comparison.SecondExpression)
            : (comparison.SecondExpression, comparison.FirstExpression);

        var column = Column(columnSide, table, qualifier, comparison, scope);
        if (!column.HasSucceeded(out var columnValue))
            return column.PassUp<QueryFilterNode>();

        var value = Value(valueSide, comparison, scope);
        if (!value.HasSucceeded(out var valueValue))
            return value.PassUp<QueryFilterNode>();

        return Ok(new QueryFilterNode { Field = columnValue, Operator = columnFirst ? ops.Operator : ops.Flipped, Value = valueValue });
    }

    [ReturnsResultCodes(20001, 91010)]
    internal static Result<QueryFilterNode> IsNull(BooleanIsNullExpression isNull, SqlTable table, string qualifier, SqlScope scope)
    {
        var column = Column(isNull.Expression, table, qualifier, isNull, scope);
        return !column.HasSucceeded(out var columnValue)
            ? column.PassUp<QueryFilterNode>()
            : Ok(new QueryFilterNode { Field = columnValue, Operator = isNull.IsNot ? "IsNotNull" : "IsNull" });
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result<QueryFilterNode> In(InPredicate list, SqlTable table, string qualifier, SqlScope scope)
    {
        if (list.Subquery is not null || list.NotDefined)
            return Refused(list, scope);

        var column = Column(list.Expression, table, qualifier, list, scope);
        if (!column.HasSucceeded(out var columnValue))
            return column.PassUp<QueryFilterNode>();

        var values = new List<object?>(list.Values.Count);
        foreach (var expression in list.Values)
        {
            var value = Constant(expression, list, scope);
            if (!value.HasSucceeded(out var valueValue))
                return value.PassUp<QueryFilterNode>();

            values.Add(valueValue);
        }

        return Ok(new QueryFilterNode { Field = columnValue, Operator = "In", Value = JsonSerializer.SerializeToElement(values) });
    }

    // LIKE 'x%' starts with, '%x' ends with, '%x%' contains, 'x' equals; any other pattern stays refused.
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result<QueryFilterNode> Like(LikePredicate like, SqlTable table, string qualifier, SqlScope scope)
    {
        if (like.NotDefined || like.EscapeExpression is not null)
            return Refused(like, scope);

        var column = Column(like.FirstExpression, table, qualifier, like, scope);
        if (!column.HasSucceeded(out var columnValue))
            return column.PassUp<QueryFilterNode>();

        var pattern = Constant(like.SecondExpression, like, scope);
        if (!pattern.HasSucceeded(out var patternValue))
            return pattern.PassUp<QueryFilterNode>();

        return patternValue is string text && LikePatterns.TryRead(text, out var op, out var literal)
            ? Ok(new QueryFilterNode { Field = columnValue, Operator = op, Value = JsonSerializer.SerializeToElement(literal) })
            : Refused(like, scope);
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result<QueryFilterNode> Between(BooleanTernaryExpression between, SqlTable table, string qualifier, SqlScope scope)
    {
        var column = Column(between.FirstExpression, table, qualifier, between, scope);
        var low = Value(between.SecondExpression, between, scope);
        var high = Value(between.ThirdExpression, between, scope);
        if (!column.HasSucceeded(out var columnValue))
            return column.PassUp<QueryFilterNode>();

        if (!low.HasSucceeded(out var lowValue))
            return low.PassUp<QueryFilterNode>();

        if (!high.HasSucceeded(out var highValue))
            return high.PassUp<QueryFilterNode>();

        var inside = between.TernaryExpressionType != BooleanTernaryExpressionType.NotBetween;
        return Ok(new QueryFilterNode
        {
            Logic = inside ? "And" : "Or",
            Nodes =
            [
                new QueryFilterNode { Field = columnValue, Operator = inside ? "GreaterThanOrEqual" : "LessThan", Value = lowValue },
                new QueryFilterNode { Field = columnValue, Operator = inside ? "LessThanOrEqual" : "GreaterThan", Value = highValue },
            ],
        });
    }

    // The table column a reference names, by its own name, under the table's qualifier if one is written.
    [ReturnsResultCodes(20001, 91010)]
    private static Result<string> Column(ScalarExpression expression, SqlTable table, string qualifier, TSqlFragment condition, SqlScope scope)
    {
        if (expression is not ColumnReferenceExpression { MultiPartIdentifier: { } parts })
            return Refused(condition, scope).PassUp<string>();

        var written = parts.Identifiers.Select(i => i.Value).ToList();
        var qualified = written.Count < 2 || string.Equals(written[^2], qualifier, StringComparison.OrdinalIgnoreCase);
        var column = table.Columns.FirstOrDefault(c => string.Equals(c.Name, written[^1], StringComparison.OrdinalIgnoreCase));
        if (!qualified || column is null)
            return SqlRefusal.Refuse<string>(SqlServerErrors.InvalidColumnName(string.Join('.', written), expression.StartLine), scope.Context.Logger);

        return column.IsQueryable ? Result<string>.Succeeded(column.Name) : Refused(condition, scope).PassUp<string>();
    }

    // A comparand: evaluated now, before the query runs. A NULL never compares true, so it is refused with the reason.
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<JsonElement?> Value(ScalarExpression expression, TSqlFragment condition, SqlScope scope)
    {
        var value = Constant(expression, condition, scope);
        if (!value.HasSucceeded(out var valueValue))
            return value.PassUp<JsonElement?>();

        if (valueValue is null)
        {
            return SqlRefusal.Refuse<JsonElement?>(SqlServerErrors.NotSupported(
                $"{SqlText.Of(condition)}: a comparison with NULL is never true; use IS NULL", condition.StartLine), scope.Context.Logger);
        }

        return valueValue is byte[]
            ? Refused(condition, scope).PassUp<JsonElement?>()
            : Result<JsonElement?>.Succeeded(JsonSerializer.SerializeToElement(valueValue));
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<object?> Constant(ScalarExpression expression, TSqlFragment condition, SqlScope scope)
        => FragmentSearch.ReadsColumns(expression)
            ? Refused(condition, scope).PassUp<object?>()
            : SqlExpressions.Evaluate(expression, scope);

    [ReturnsResultCodes]
    private static Result<QueryFilterNode> Ok(QueryFilterNode node) => Result<QueryFilterNode>.Succeeded(node);

    [ReturnsResultCodes(20001)]
    private static Result<QueryFilterNode> Refused(TSqlFragment condition, SqlScope scope)
        => SqlRefusal.Refuse<QueryFilterNode>(
            SqlServerErrors.NotSupported($"{SqlText.Of(condition)} (a condition the data set's store cannot run)", condition.StartLine),
            scope.Context.Logger);
}
