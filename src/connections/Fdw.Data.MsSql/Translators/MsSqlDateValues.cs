using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Fdw.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Rows;
using Fdw.Data.MsSql.Logging;
using Fdw.Data.MsSql.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql;

/// <summary>
/// The one refusal of a value a SQL Server date column cannot take (FDW-4726): <c>MSSQL-21030</c>, naming the container, the column and the kind of value, never the value. The bulk plan, the
/// serial insert and the serial update all refuse through it, so a value fails the same way however the rows travel and before it reaches the database.
/// </summary>
internal static class MsSqlDateValues
{
    /// <summary>The type a date column takes (DateOnly or DateTime), or null when the field is not a date field. A field typed object whose type is named DateTime is a DateTime column, as the bulk plan makes it.</summary>
    /// <param name="field">The field.</param>
    /// <returns>The column type, or null.</returns>
    internal static Type? DateColumnType(IField field)
    {
        var clr = field.FieldType.ClrType.WithoutNullable();
        if (clr == typeof(DateOnly) || clr == typeof(DateTime))
        {
            return clr;
        }

        return clr == typeof(object) && string.Equals(field.FieldType.TypeName, "DateTime", StringComparison.Ordinal) ? typeof(DateTime) : null;
    }

    /// <summary>The coded failure for a value a date column cannot take; logs it too.</summary>
    /// <param name="container">The container name.</param>
    /// <param name="column">The column name.</param>
    /// <param name="value">The value: only its kind is reported.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The failure, code InvalidDateValue.</returns>
    [ReturnsResultCodes(21030)]
    internal static Result Invalid(string container, string column, object value, ILogger logger)
    {
        var kind = value.GetType().Name;
        return Failure.From(MsSqlDataResultCodes.ByName("InvalidDateValue"), logger, ResultDetails.Create("Container", container, "Column", column, "ValueKind", kind));
    }

    /// <summary>The refusal of the first value in <paramref name="rows"/> that a date field in <paramref name="fields"/> cannot take, or a success when every value fits.</summary>
    /// <param name="container">The container name.</param>
    /// <param name="fields">The fields the statement writes.</param>
    /// <param name="rows">The rows (entities or dictionaries) being written.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The failure, or a success.</returns>
    [ReturnsResultCodes(21030)]
    internal static Result Refusal(string container, IEnumerable<IField> fields, IEnumerable rows, ILogger logger)
    {
        var dateFields = new List<(IField Field, Type Column)>();
        foreach (var field in fields)
        {
            if (DateColumnType(field) is { } column)
            {
                dateFields.Add((field, column));
            }
        }

        if (dateFields.Count == 0)
        {
            return Result.Succeeded();
        }

        foreach (var row in rows)
        {
            foreach (var (field, column) in dateFields)
            {
                if (RowValues.TryRead(row, field.Name, out var value, out _) && value is not null && !MsSqlBulkCopyColumnValue.TryFit(column, value, out _))
                {
                    return Invalid(container, field.Name, value, logger);
                }
            }
        }

        return Result.Succeeded();
    }

    /// <summary>The refusal of the first value in <paramref name="rows"/> that a date column among <paramref name="columns"/> cannot take (an upsert's write columns), or a success.</summary>
    /// <param name="container">The container.</param>
    /// <param name="columns">The names of the columns the statement writes.</param>
    /// <param name="rows">The rows being written.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The failure, or a success.</returns>
    [ReturnsResultCodes(21030)]
    internal static Result Refusal(IStorageContainer container, IReadOnlyCollection<string> columns, IEnumerable rows, ILogger logger)
        => Refusal(container.Name, container.Schema.Fields.Where(f => columns.Contains(f.Name, StringComparer.Ordinal)), rows, logger);

    /// <summary>
    /// The refusal of the first filter value a date column cannot be compared with, or a success. A pattern match is left alone (its value is text by design), and so is any value that is
    /// not plain (text, a number or a flag): a subquery or a reference is not a date to refuse.
    /// </summary>
    /// <param name="container">The container name.</param>
    /// <param name="fields">The container's fields.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="filter">The filter, or null.</param>
    /// <returns>The failure, or a success.</returns>
    [ReturnsResultCodes(21030)]
    internal static Result Refusal(string container, IEnumerable<IField> fields, IFilterExpression? filter, ILogger logger)
    {
        if (filter?.Root is null)
        {
            return Result.Succeeded();
        }

        var dates = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            if (DateColumnType(field) is { } column)
            {
                dates[field.Name] = column;
            }
        }

        return dates.Count == 0 ? Result.Succeeded() : Node(container, filter.Root, dates, logger);
    }

    [ReturnsResultCodes(21030)]
    private static Result Node(string container, IFilterNode node, Dictionary<string, Type> dates, ILogger logger)
    {
        if (node is FilterGroup group)
        {
            foreach (var child in group.Nodes)
            {
                var childChecked = Node(container, child, dates, logger);
                if (!childChecked.IsSuccess)
                {
                    return childChecked;
                }
            }

            return Result.Succeeded();
        }

        return node is FilterCondition condition ? Condition(container, condition, dates, logger) : Result.Succeeded();
    }

    [ReturnsResultCodes(21030)]
    private static Result Condition(string container, FilterCondition condition, Dictionary<string, Type> dates, ILogger logger)
    {
        if (condition.Operator.IsPatternMatch || !condition.Operator.RequiresValue || condition.Value is null || !dates.TryGetValue(condition.PropertyName, out var column))
        {
            return Result.Succeeded();
        }

        var values = condition.Value is IEnumerable list and not string and not byte[] ? list.Cast<object?>() : new[] { condition.Value };
        foreach (var value in values)
        {
            if (value is not null && IsPlain(value) && !MsSqlBulkCopyColumnValue.TryFit(column, value, out _))
            {
                return Invalid(container, condition.PropertyName, value, logger);
            }
        }

        return Result.Succeeded();
    }

    private static bool IsPlain(object value) => value is string or decimal || value.GetType().IsPrimitive;
}
