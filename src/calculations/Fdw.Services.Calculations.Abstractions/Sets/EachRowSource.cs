using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.Runtime;
using Fdw.Services.Calculations.Abstractions.Trees;

namespace Fdw.Services.Calculations.Abstractions.Sets;

/// <summary>One output row per input row of a table, optionally dropping the rows a condition rejects.</summary>
public sealed class EachRowSource : RowSourceDefinition
{
    private readonly string _table;
    private readonly CalculationNode? _condition;
    private readonly CalculationNode[] _where;

    /// <summary>Initializes a new instance of the <see cref="EachRowSource"/> class.</summary>
    /// <param name="table">The table whose rows drive the output.</param>
    /// <param name="where">A condition a row must meet to produce an output row, or null to keep every row.</param>
    public EachRowSource(string table, CalculationNode? where = null)
    {
        _table = table;
        _condition = where;
        _where = where is null
            ? []
            : [CalculationNode.Of("When", where, CalculationNode.FromDecimal(1m), CalculationNode.FromDecimal(0m))];
    }

    /// <inheritdoc />
    public override string Kind => "Each";

    /// <inheritdoc />
    public override CalculationNode? Condition => _condition;

    /// <inheritdoc />
    public override IReadOnlyList<CalculationNode> Formulas => _where;

    /// <inheritdoc />
    public override string? TableName => _table;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<IReadOnlyList<DriverRow>> Drivers(string output, SetRunScope scope, IReadOnlyList<ICompiledCalculation> compiled)
    {
        var rows = scope.Table(output, _table);
        if (!rows.HasSucceeded(out var rowsValue))
        {
            return rows.PassUp<IReadOnlyList<DriverRow>>();
        }

        var drivers = new List<DriverRow>(rowsValue!.Count);
        foreach (var row in rowsValue)
        {
            var record = SetRecord.Merge(scope.Scalars, row);
            var kept = Keeps(compiled, record);
            if (!kept.HasSucceeded(out var keptValue))
            {
                return kept.PassUp<IReadOnlyList<DriverRow>>();
            }

            if (keptValue is true)
            {
                drivers.Add(new DriverRow(record));
            }
        }

        var limit = WithinLimit(output, drivers.Count, scope);
        return !limit.IsSuccess ? limit.PassUp<IReadOnlyList<DriverRow>>() : Result<IReadOnlyList<DriverRow>>.Succeeded(drivers);
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<bool> Keeps(IReadOnlyList<ICompiledCalculation> compiled, IReadOnlyDictionary<string, object?> record)
    {
        if (compiled.Count == 0)
        {
            return Result<bool>.Succeeded(true);
        }

        var value = SetValue.Of(compiled[0], record);
        return !value.HasSucceeded(out var valueValue) ? value.PassUp<bool>() : Result<bool>.Succeeded(valueValue == 1m);
    }
}
