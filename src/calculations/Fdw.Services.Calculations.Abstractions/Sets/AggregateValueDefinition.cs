using System;
using System.Collections.Generic;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Calculations.Abstractions.Sets;

/// <summary>A total over one column of a table. Over a group's rows when the output is one row per group of that table, otherwise over the whole table.</summary>
public abstract class AggregateValueDefinition : DerivedValueDefinition
{
    /// <summary>Initializes a new instance of the <see cref="AggregateValueDefinition"/> class.</summary>
    /// <param name="name">The name formulas read the value under.</param>
    /// <param name="table">The table the column is in.</param>
    /// <param name="column">The column that is totalled.</param>
    protected AggregateValueDefinition(string name, string table, string column)
        : base(name, table)
    {
        Column = column;
    }

    /// <inheritdoc />
    public sealed override string Column { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public sealed override Result<object?> Compute(string output, DriverRow driver, SetRunScope scope)
    {
        if (driver.ScopeRows is not null && string.Equals(driver.ScopeTable, Table, StringComparison.Ordinal))
        {
            return Total(output, driver.ScopeRows, scope.Logger);
        }

        var memoKey = string.Concat(GetType().Name, "\u001f", Table, "\u001f", Column);
        if (scope.Memo.TryGetValue(memoKey, out var known))
        {
            return known is null ? Result<object?>.NoValue() : Result<object?>.Succeeded(known);
        }

        var table = scope.Table(output, Table);
        if (!table.HasSucceeded(out var tableValue))
        {
            return table.PassUp<object?>();
        }

        var total = Total(output, tableValue!, scope.Logger);
        if (total.HasSucceeded(out var totalValue))
        {
            scope.Memo[memoKey] = totalValue;
        }

        return total;
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<object?> Total(string output, IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, ILogger logger)
    {
        var values = Collect(output, rows, logger);
        return !values.HasSucceeded(out var valuesValue) ? values.PassUp<object?>() : (Fold(valuesValue!)) is { } found ? Result<object?>.Succeeded(found) : Result<object?>.NoValue();
    }

    /// <summary>Folds the non-empty values of the column into the total.</summary>
    /// <param name="values">The values, in row order.</param>
    /// <returns>The total, or null when there is nothing to total and no total of nothing exists.</returns>
    protected abstract decimal? Fold(IReadOnlyList<decimal> values);

    /// <summary>
    /// Reads one cell of the column for this aggregate. A total, average, minimum or maximum needs an exact number; a kind whose
    /// answer does not depend on the value (a count) overrides this to accept any cell that holds one.
    /// </summary>
    /// <param name="output">The output being built, which places a refusal.</param>
    /// <param name="raw">The cell's value.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The number it stands for, or none for an empty cell.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual Result<decimal?> Read(string output, object? raw, ILogger logger) => SetNumbers.Read(output, Column, raw, logger);

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<List<decimal>> Collect(string output, IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, ILogger logger)
    {
        var values = new List<decimal>(rows.Count);
        foreach (var row in rows)
        {
            if (!row.TryGetValue(Column, out var raw))
            {
                return SetFailure.Of<List<decimal>>("SetColumnMissing", logger, output, $"table '{Table}' has a row without column '{Column}'");
            }

            var number = Read(output, raw, logger);
            if (!number.HasSucceeded(out var numberValue))
            {
                return number.PassUp<List<decimal>>();
            }

            if (numberValue is { } value)
            {
                values.Add(value);
            }
        }

        return Result<List<decimal>>.Succeeded(values);
    }
}
