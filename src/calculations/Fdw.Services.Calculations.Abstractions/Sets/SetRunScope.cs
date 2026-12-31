using System;
using System.Collections.Generic;
using System.Globalization;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Calculations.Abstractions.Sets;

/// <summary>
/// What one evaluation of a calculation set works on: the single values, the tables by name and the limits. It also holds the
/// lookup indexes built so far, so a table is indexed once per run.
/// </summary>
public sealed class SetRunScope
{
    private readonly IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>> _tables;
    private readonly Dictionary<string, Dictionary<string, IReadOnlyDictionary<string, object?>>> _indexes = new(StringComparer.Ordinal);

    /// <summary>Initializes a new instance of the <see cref="SetRunScope"/> class.</summary>
    /// <param name="scalars">The single values the calculation reads by name.</param>
    /// <param name="tables">The rows of each table input, by the table's name.</param>
    /// <param name="limits">The limits on rows.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    public SetRunScope(
        IReadOnlyDictionary<string, object?> scalars,
        IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>> tables,
        SetLimits limits,
        ILogger logger)
    {
        Scalars = scalars;
        _tables = tables;
        Limits = limits;
        Logger = logger;
    }

    /// <summary>Gets the single values the calculation reads by name.</summary>
    public IReadOnlyDictionary<string, object?> Scalars { get; }

    /// <summary>Gets the totals worked out over a whole table so far, so one is worked out once per run and not once per row.</summary>
    public Dictionary<string, object?> Memo { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the limits on rows.</summary>
    public SetLimits Limits { get; }

    /// <summary>Gets the logger a refusal of this run is written to.</summary>
    public ILogger Logger { get; }

    /// <summary>Turns a value into the text two rows are compared by: the same value written the same way.</summary>
    /// <param name="value">The key value.</param>
    /// <returns>The key text.</returns>
    public static string KeyText(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>Gets the rows of a table input.</summary>
    /// <param name="output">The output asking, for a refusal.</param>
    /// <param name="name">The table's name.</param>
    /// <returns>The rows, or a refusal when the run supplied no such table.</returns>
    [ReturnsResultCodes(22022)]
    public Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>> Table(string output, string name) =>
        _tables.TryGetValue(name, out var rows)
            ? Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>>.Succeeded(rows)
            : SetFailure.Of<IReadOnlyList<IReadOnlyDictionary<string, object?>>>("SetTableMissing", Logger, output, $"table '{name}' was not supplied");

    /// <summary>Gets a table indexed by one column, building the index the first time.</summary>
    /// <param name="output">The output asking, for a refusal.</param>
    /// <param name="table">The table's name.</param>
    /// <param name="keyColumn">The column the rows are found by.</param>
    /// <returns>The index, or a refusal when the table is missing, too large, lacks the column, or has two rows for one key.</returns>
    [ReturnsResultCodes(22025, 91010)]
    [ReturnsResultCodeRange(22021, 22023)]
    public Result<Dictionary<string, IReadOnlyDictionary<string, object?>>> Index(string output, string table, string keyColumn)
    {
        var cacheKey = string.Concat(table, "\u001f", keyColumn);
        if (_indexes.TryGetValue(cacheKey, out var cached))
        {
            return Result<Dictionary<string, IReadOnlyDictionary<string, object?>>>.Succeeded(cached);
        }

        var rows = Table(output, table);
        if (!rows.HasSucceeded(out var rowsValue))
        {
            return rows.PassUp<Dictionary<string, IReadOnlyDictionary<string, object?>>>();
        }

        var built = Build(output, table, keyColumn, rowsValue!);
        if (built.HasSucceeded(out var builtValue))
        {
            _indexes[cacheKey] = builtValue!;
        }

        return built;
    }

    [ReturnsResultCodes(22021, 22023, 22025)]
    private Result<Dictionary<string, IReadOnlyDictionary<string, object?>>> Build(
        string output, string table, string keyColumn, IReadOnlyList<IReadOnlyDictionary<string, object?>> rows)
    {
        if (rows.Count > Limits.MaxLookupRows)
        {
            return SetFailure.Of<Dictionary<string, IReadOnlyDictionary<string, object?>>>(
                "SetRowLimitExceeded", Logger, output, $"lookup table '{table}' has {rows.Count} rows; the limit is {Limits.MaxLookupRows}");
        }

        var index = new Dictionary<string, IReadOnlyDictionary<string, object?>>(rows.Count, StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (!row.TryGetValue(keyColumn, out var key))
            {
                return SetFailure.Of<Dictionary<string, IReadOnlyDictionary<string, object?>>>(
                    "SetColumnMissing", Logger, output, $"lookup table '{table}' has a row without column '{keyColumn}'");
            }

            var text = KeyText(key);
            if (index.ContainsKey(text))
            {
                return SetFailure.Of<Dictionary<string, IReadOnlyDictionary<string, object?>>>(
                    "SetLookupKeyAmbiguous", Logger, output, $"lookup table '{table}' has two rows with {keyColumn} '{text}'");
            }

            index[text] = row;
        }

        return Result<Dictionary<string, IReadOnlyDictionary<string, object?>>>.Succeeded(index);
    }
}
