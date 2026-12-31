using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Logging;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests;

/// <summary>The rows of one scratch container, held by the scenario that gave them and gone with it.</summary>
/// <remarks>
/// Why the rows are held in memory and not in a table: the data gateway reaches only containers that are configured, only some kinds of connection
/// can make one, and a table outlives a host that stops. Rows held by the scenario work over every connection, no other run can reach them, and
/// there is nothing to remove.
/// </remarks>
internal sealed class DataTestScratchRows
{
    private readonly string _name;
    private readonly RecordSchema _schema;
    private readonly List<IReadOnlyDictionary<string, object?>> _rows;

    private DataTestScratchRows(string name, DataTestTable table)
    {
        _name = name;
        Columns = table.Header.ToHashSet(StringComparer.OrdinalIgnoreCase);
        _schema = new RecordSchema([.. table.Header.Select((column, ordinal) => new RecordField(column, ordinal))]);
        _rows =
        [
            .. table.Body.Select(cells => table.Header.Zip(cells)
                .ToDictionary(cell => cell.First, cell => Value(cell.Second), StringComparer.OrdinalIgnoreCase)),
        ];
    }

    /// <summary>Gets the names of the container's columns.</summary>
    public IReadOnlySet<string> Columns { get; }

    /// <summary>Reads a step's table. A cell is read as a filter's value is; an empty cell is no value.</summary>
    /// <param name="name">The scratch container's name.</param>
    /// <param name="table">The table, its first row the column names.</param>
    /// <param name="logger">The logger of the run.</param>
    /// <returns>The rows; or the column the table has twice.</returns>
    [ReturnsResultCodes(22021)]
    public static Result<DataTestScratchRows> Read(string name, DataTestTable table, ILogger<DataTestRunContext> logger)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return table.Header.FirstOrDefault(column => !seen.Add(column)) is { } repeated
            ? Failure.From(DataTestRunLog<DataTestRunContext>.ScratchColumnTwice(logger, name, repeated))
            : Result<DataTestScratchRows>.Succeeded(new DataTestScratchRows(name, table));
    }

    /// <summary>Opens the rows a filter keeps.</summary>
    /// <param name="filter">The filter, or null for every row.</param>
    /// <param name="logger">The logger of the run.</param>
    /// <returns>The rows; or the column the filter reads and the container does not have; or the refusal of a filter that compares a date with an offset and one without.</returns>
    [ReturnsResultCodes(21005, 22010, 91010)]
    public Result<IRecordSource<DataRecord>> Open(IFilterExpression? filter, ILogger<DataTestRunContext> logger)
    {
        if (filter?.Root is not { } root)
            return Result<IRecordSource<DataRecord>>.Succeeded(new RowListRecordSource(_schema, _rows));

        if (FilterNodeKinds.Conditions(root).FirstOrDefault(condition => _schema.GetFieldOrdinal(condition.PropertyName) < 0) is { } absent)
            return Failure.From(DataTestRunLog<DataTestRunContext>.FieldNotReturned(logger, _name, absent.PropertyName));

        var kept = InMemoryQuery.Kept(_rows, row => row, root, logger);
        return !kept.HasSucceeded(out var rows) || rows is null
            ? kept.PassUp<IRecordSource<DataRecord>>()
            : Result<IRecordSource<DataRecord>>.Succeeded(new RowListRecordSource(_schema, rows));
    }

    private static object? Value(string cell) => cell.Length == 0 ? null : LoadFilterExpressions.ReadValue(cell);
}
