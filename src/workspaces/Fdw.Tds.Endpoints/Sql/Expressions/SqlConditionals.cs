using System;
using Fdw.Results;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Fdw.Tds.Endpoints.Sql.Expressions;

/// <summary>
/// CASE, COALESCE, NULLIF and IIF: the expressions that choose a value.
/// </summary>
/// <remarks>Only the branch chosen is evaluated, so a branch that would fail is never reached when it is not taken.</remarks>
public static class SqlConditionals
{
    /// <summary>Evaluates CASE WHEN condition THEN value ... ELSE value END.</summary>
    /// <param name="expression">The expression as parsed.</param>
    /// <param name="scope">What it is evaluated against.</param>
    /// <returns>The chosen value, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<object?> Searched(SearchedCaseExpression expression, SqlScope scope)
    {
        foreach (var when in expression.WhenClauses)
        {
            var holds = SqlPredicates.Evaluate(when.WhenExpression, scope);
            if (!holds.HasSucceeded(out var holdsValue))
                return holds.PassUp<object?>();

            if (holdsValue == true)
                return SqlExpressions.Evaluate(when.ThenExpression, scope);
        }

        return Else(expression.ElseExpression, scope);
    }

    /// <summary>Evaluates CASE input WHEN value THEN value ... ELSE value END.</summary>
    /// <param name="expression">The expression as parsed.</param>
    /// <param name="scope">What it is evaluated against.</param>
    /// <returns>The chosen value, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<object?> Simple(SimpleCaseExpression expression, SqlScope scope)
    {
        var input = SqlExpressions.Evaluate(expression.InputExpression, scope);
        if (!input.HasSucceeded(out var inputValue))
            return input;

        foreach (var when in expression.WhenClauses)
        {
            var candidate = SqlExpressions.Evaluate(when.WhenExpression, scope);
            if (!candidate.HasSucceeded(out var candidateValue))
                return candidate;

            if (Same(inputValue, candidateValue))
                return SqlExpressions.Evaluate(when.ThenExpression, scope);
        }

        return Else(expression.ElseExpression, scope);
    }

    /// <summary>Evaluates COALESCE: the first argument that is not NULL.</summary>
    /// <param name="expression">The expression as parsed.</param>
    /// <param name="scope">What it is evaluated against.</param>
    /// <returns>The value, NULL when every argument is, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<object?> Coalesce(CoalesceExpression expression, SqlScope scope)
    {
        foreach (var candidate in expression.Expressions)
        {
            var value = SqlExpressions.Evaluate(candidate, scope);
            if (!value.HasSucceeded(out var valueValue) || valueValue is not null)
                return value;
        }

        return Result<object?>.NoValue();
    }

    /// <summary>Evaluates NULLIF: NULL when its arguments are equal, else the first.</summary>
    /// <param name="expression">The expression as parsed.</param>
    /// <param name="scope">What it is evaluated against.</param>
    /// <returns>The value, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<object?> NullIf(NullIfExpression expression, SqlScope scope)
    {
        var first = SqlExpressions.Evaluate(expression.FirstExpression, scope);
        if (!first.HasSucceeded(out var firstValue))
            return first;

        var second = SqlExpressions.Evaluate(expression.SecondExpression, scope);
        if (!second.HasSucceeded(out var secondValue))
            return second;

        return Same(firstValue, secondValue) ? Result<object?>.NoValue() : first;
    }

    /// <summary>Evaluates IIF(condition, then, else).</summary>
    /// <param name="expression">The expression as parsed.</param>
    /// <param name="scope">What it is evaluated against.</param>
    /// <returns>The chosen value, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<object?> IIf(IIfCall expression, SqlScope scope)
    {
        var holds = SqlPredicates.Evaluate(expression.Predicate, scope);
        if (!holds.HasSucceeded(out var holdsValue))
            return holds.PassUp<object?>();

        return SqlExpressions.Evaluate(holdsValue == true ? expression.ThenExpression : expression.ElseExpression, scope);
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<object?> Else(ScalarExpression? otherwise, SqlScope scope)
        => otherwise is null ? Result<object?>.NoValue() : SqlExpressions.Evaluate(otherwise, scope);

    // Equal, and neither NULL: a NULL equals nothing, not even another NULL.
    private static bool Same(object? left, object? right)
        => left is not null && right is not null && SqlValues.TryCompare(left, right, out var order) && order == 0;
}
