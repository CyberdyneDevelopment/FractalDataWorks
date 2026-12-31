using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Pipelines.Loads;

/// <summary>
/// Reads the text of a load step's <c>filterExpression</c> into the data layer's filter expression (FDW-1109), in the
/// same language the Filter transform reads: <c>field op value</c> with ==, !=, &gt;=, &lt;=, &gt;, &lt;, contains,
/// startswith and endswith, <c>field == null</c> and <c>field != null</c>, joined with AND / OR and grouped with
/// parentheses. A value in quotes is text; an unquoted one is read as a boolean, a whole number, a decimal, an ISO date
/// or, failing those, text.
/// </summary>
/// <remarks>
/// Why a parser here and not the Filter transform's evaluator: a set-based load never sees the rows, so the condition has
/// to reach the database as a filter expression the translator renders with parameters. Anything the language does not
/// state is refused with the reason; nothing is guessed.
/// </remarks>
public static class LoadFilterExpressions
{
    private static readonly string[] OrSeparators = [" || ", " OR "];
    private static readonly string[] AndSeparators = [" && ", " AND "];
    private static readonly (string Token, string Operator)[] WordOperators =
        [(" contains ", "Contains"), (" startswith ", "StartsWith"), (" endswith ", "EndsWith")];
    private static readonly (string Token, string Operator)[] SymbolOperators =
        [(">=", "GreaterThanOrEqual"), ("<=", "LessThanOrEqual"), ("!=", "NotEqual"), ("==", "Equal"), (">", "GreaterThan"), ("<", "LessThan")];
    private static readonly Regex FieldName = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly HashSet<string> PlainNamesOnly = new(StringComparer.Ordinal);
    private static readonly Regex DateStart = new(@"^\d{4}-\d{2}-\d{2}", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    /// <summary>Reads a filter expression.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="owner">What the expression belongs to, for the refusal message.</param>
    /// <param name="text">The expression text, with any run parameter references already resolved.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The filter expression, or a failure saying what could not be read.</returns>
    [ReturnsResultCodes(20216)]
    public static Result<IFilterExpression> Parse<TOwner>(string owner, string text, ILogger<TOwner> logger) => Parse(owner, text, PlainNamesOnly, logger);

    /// <summary>Reads a filter expression over fields the caller knows, whose names may hold characters a plain name does not, such as a dot.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="owner">What the expression belongs to, for the refusal message.</param>
    /// <param name="text">The expression text, with any run parameter references already resolved.</param>
    /// <param name="fields">The names of the fields. A name that is not plain is read only when it is one of them.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The filter expression, or a failure saying what could not be read.</returns>
    /// <remarks>
    /// Why the caller gives the names and the pattern is not widened (FDW-10305): in a filter that reaches a container, a dot parts the container from its
    /// column, so a dotted name nobody declared could read another column than the one meant.
    /// </remarks>
    [ReturnsResultCodes(20216)]
    public static Result<IFilterExpression> Parse<TOwner>(string owner, string text, IReadOnlySet<string> fields, ILogger<TOwner> logger)
    {
        var (node, problem) = Node(text, fields);
        return node is null
            ? Failure.From(PipelineRunLog<TOwner>.FilterExpressionInvalid(logger, owner, problem!))
            : Result<IFilterExpression>.Succeeded(new FilterExpression { Root = node });
    }

    private static (IFilterNode? Node, string? Problem) Node(string text, IReadOnlySet<string> fields)
    {
        var expression = text.Trim();
        if (expression.Length == 0)
            return (null, "a condition is empty");

        var parts = Split(expression, OrSeparators);
        if (parts.Count > 1)
            return Group(LogicalOperator.Or, parts, fields);
        parts = Split(expression, AndSeparators);
        if (parts.Count > 1)
            return Group(LogicalOperator.And, parts, fields);
        return IsParenthesised(expression) ? Node(expression[1..^1], fields) : Comparison(expression, fields);
    }

    private static (IFilterNode? Node, string? Problem) Group(LogicalOperator logical, List<string> parts, IReadOnlySet<string> fields)
    {
        var nodes = new List<IFilterNode>(parts.Count);
        foreach (var part in parts)
        {
            var (node, problem) = Node(part, fields);
            if (node is null)
                return (null, problem);
            nodes.Add(node);
        }

        return (new FilterGroup { Operator = logical, Nodes = nodes }, null);
    }

    // True when the whole expression is one parenthesised group, not "(a) AND (b)".
    private static bool IsParenthesised(string expression)
    {
        if (expression[0] != '(' || expression[^1] != ')')
            return false;
        var top = TopLevel(expression);
        for (var index = 1; index < expression.Length - 1; index++)
        {
            if (expression[index] == ')' && top[index])
                return false;
        }

        return true;
    }

    // Marks each position that sits outside every quote and every parenthesis, where an operator can split the text.
    private static bool[] TopLevel(string text)
    {
        var top = new bool[text.Length];
        var depth = 0;
        var quote = '\0';
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (quote != '\0')
                quote = character == quote ? '\0' : quote;
            else if (character is '\'' or '"')
                quote = character;
            else if (character == '(')
                depth++;
            else if (character == ')')
                depth--;
            top[index] = quote == '\0' && depth == 0 && character is not ('(' or ')');
        }

        return top;
    }

    private static List<string> Split(string text, string[] separators)
    {
        var top = TopLevel(text);
        var parts = new List<string>();
        var start = 0;
        var index = 0;
        while (index < text.Length)
        {
            var length = top[index] ? SeparatorLength(text, index, separators) : 0;
            if (length > 0)
            {
                parts.Add(text[start..index]);
                index += length;
                start = index;
            }
            else
            {
                index++;
            }
        }

        parts.Add(text[start..]);
        return parts;
    }

    private static int SeparatorLength(string text, int index, string[] separators)
    {
        foreach (var separator in separators)
        {
            if (string.Compare(text, index, separator, 0, separator.Length, StringComparison.OrdinalIgnoreCase) == 0)
                return separator.Length;
        }

        return 0;
    }

    private static (IFilterNode? Node, string? Problem) Comparison(string expression, IReadOnlySet<string> fields)
    {
        if (expression.EndsWith("== null", StringComparison.OrdinalIgnoreCase))
            return NullCondition(expression[..^7], "IsNull", fields);
        if (expression.EndsWith("!= null", StringComparison.OrdinalIgnoreCase))
            return NullCondition(expression[..^7], "IsNotNull", fields);

        foreach (var (token, name) in WordOperators)
        {
            var at = IndexOutsideQuotes(expression, token);
            if (at >= 0)
                return Condition(expression[..at], name, expression[(at + token.Length)..], fields);
        }

        foreach (var (token, name) in SymbolOperators)
        {
            var at = IndexOutsideQuotes(expression, token);
            if (at >= 0)
                return Condition(expression[..at], name, expression[(at + token.Length)..], fields);
        }

        return (null, $"'{expression}' is not a comparison");
    }

    private static int IndexOutsideQuotes(string text, string token)
    {
        var quote = '\0';
        for (var index = 0; index <= text.Length - token.Length; index++)
        {
            var character = text[index];
            if (quote != '\0')
                quote = character == quote ? '\0' : quote;
            else if (character is '\'' or '"')
                quote = character;
            else if (string.Compare(text, index, token, 0, token.Length, StringComparison.OrdinalIgnoreCase) == 0)
                return index;
        }

        return -1;
    }

    private static bool IsField(string name, IReadOnlySet<string> fields) => FieldName.IsMatch(name) || fields.Contains(name);

    private static (IFilterNode? Node, string? Problem) NullCondition(string field, string operatorName, IReadOnlySet<string> fields)
    {
        var name = field.Trim();
        return IsField(name, fields)
            ? (new FilterCondition { PropertyName = name, Operator = FilterOperators.ByName(operatorName) }, null)
            : (null, $"'{name}' is not a field name");
    }

    private static (IFilterNode? Node, string? Problem) Condition(string field, string operatorName, string value, IReadOnlySet<string> fields)
    {
        var name = field.Trim();
        var text = value.Trim();
        if (!IsField(name, fields))
            return (null, $"'{name}' is not a field name");
        if (text.Length == 0)
            return (null, $"the comparison of '{name}' names no value");
        return (new FilterCondition { PropertyName = name, Operator = FilterOperators.ByName(operatorName), Value = ReadValue(text) }, null);
    }

    /// <summary>Reads one value as the value of a comparison is read: text in quotes, else a boolean, a whole number, a decimal, an ISO date or, failing those, text. A date with a time zone offset is a moment; one without stays as written, with no time zone filled in (FDW-10361).</summary>
    /// <param name="text">The value's text.</param>
    /// <returns>The value.</returns>
    public static object ReadValue(string text)
    {
        if (text.Length >= 2 && text[0] is '\'' or '"' && text[^1] == text[0])
            return text[1..^1];
        if (bool.TryParse(text, out var flag))
            return flag;
        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole))
            return whole;
        if (decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
            return number;
        if (DateStart.IsMatch(text) && DateText.WithOffset(text) is { } moment)
            return moment;
        if (DateStart.IsMatch(text) && DateText.WithoutOffset(text) is { } written)
            return written;
        return text;
    }
}
