using System;
using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.Runtime;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Calculations.Abstractions.Sets;

/// <summary>One output row per distinct group of a table's rows, with the group's key columns readable and totals taken over the group.</summary>
public sealed class EachGroupSource : RowSourceDefinition
{
    private readonly string _table;
    private readonly IReadOnlyList<string> _by;

    /// <summary>Initializes a new instance of the <see cref="EachGroupSource"/> class.</summary>
    /// <param name="table">The table that is grouped.</param>
    /// <param name="by">The columns whose values define a group.</param>
    public EachGroupSource(string table, IReadOnlyList<string> by)
    {
        _table = table;
        _by = by;
    }

    /// <inheritdoc />
    public override string Kind => "EachGroup";

    /// <inheritdoc />
    public override IReadOnlyList<string> GroupBy => _by;

    /// <inheritdoc />
    public override string? TableName => _table;

    /// <inheritdoc />
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(22021, 22023)]
    public override Result<IReadOnlyList<DriverRow>> Drivers(string output, SetRunScope scope, IReadOnlyList<ICompiledCalculation> compiled)
    {
        var rows = scope.Table(output, _table);
        if (!rows.HasSucceeded(out var rowsValue))
        {
            return rows.PassUp<IReadOnlyList<DriverRow>>();
        }

        var groups = new Dictionary<string, List<IReadOnlyDictionary<string, object?>>>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var row in rowsValue!)
        {
            var key = KeyOf(output, row, scope.Logger);
            if (!key.HasSucceeded(out var keyValue))
            {
                return key.PassUp<IReadOnlyList<DriverRow>>();
            }

            if (!groups.TryGetValue(keyValue!, out var members))
            {
                members = [];
                groups[keyValue!] = members;
                order.Add(keyValue!);
            }

            members.Add(row);
        }

        return Build(output, scope, groups, order);
    }

    [ReturnsResultCodes(22023)]
    private Result<string> KeyOf(string output, IReadOnlyDictionary<string, object?> row, ILogger logger)
    {
        var parts = new List<string>(_by.Count);
        foreach (var column in _by)
        {
            if (!row.TryGetValue(column, out var value))
            {
                return SetFailure.Of<string>("SetColumnMissing", logger, output, $"table '{_table}' has a row without group column '{column}'");
            }

            parts.Add(SetRunScope.KeyText(value));
        }

        return Result<string>.Succeeded(string.Join("\u001f", parts));
    }

    [ReturnsResultCodes(22021, 91010)]
    private Result<IReadOnlyList<DriverRow>> Build(
        string output, SetRunScope scope, Dictionary<string, List<IReadOnlyDictionary<string, object?>>> groups, List<string> order)
    {
        var limit = WithinLimit(output, order.Count, scope);
        if (!limit.IsSuccess)
        {
            return limit.PassUp<IReadOnlyList<DriverRow>>();
        }

        var drivers = new List<DriverRow>(order.Count);
        foreach (var key in order)
        {
            var members = groups[key];
            var record = SetRecord.Merge(scope.Scalars, new Dictionary<string, object?>(StringComparer.Ordinal));
            foreach (var column in _by)
            {
                record[column] = members[0][column];
            }

            drivers.Add(new DriverRow(record, _table, members));
        }

        return Result<IReadOnlyList<DriverRow>>.Succeeded(drivers);
    }
}
