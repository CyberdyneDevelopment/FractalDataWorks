using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.Runtime;
using Fdw.Services.Calculations.Abstractions.Sets;

namespace Fdw.Services.Calculations.Sets;

/// <summary>One output of a compiled set: its definition, its compiled formulas, and the derived values it actually reads.</summary>
internal sealed class CompiledOutput
{
    private readonly IReadOnlyList<ICompiledCalculation> _sources;
    private readonly ICompiledCalculation? _columns;
    private readonly IReadOnlyList<DerivedValueDefinition> _derived;

    internal CompiledOutput(
        TableOutputDefinition definition,
        IReadOnlyList<ICompiledCalculation> sources,
        ICompiledCalculation? columns,
        IReadOnlyList<DerivedValueDefinition> derived)
    {
        Definition = definition;
        _sources = sources;
        _columns = columns;
        _derived = derived;
    }

    internal TableOutputDefinition Definition { get; }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>> Evaluate(SetRunScope scope, SetRowFailureHandler onRowFailure)
    {
        var drivers = Definition.Rows.Drivers(Definition.Name, scope, _sources);
        if (!drivers.HasSucceeded(out var driversValue))
        {
            return drivers.PassUp<IReadOnlyList<IReadOnlyDictionary<string, object?>>>();
        }

        var rows = new List<IReadOnlyDictionary<string, object?>>(driversValue!.Count);
        var state = new CalculationRunState();
        foreach (var driver in driversValue)
        {
            var row = Build(driver, scope, state);
            if (!row.HasSucceeded(out var rowValue))
            {
                // Why the caller decides: a row that cannot be built is dropped or fails the set by the caller's rule, never by a default here.
                var failure = new SetRowFailure(Definition.Name, driver.Values, string.Join("; ", row.Messages.Select(message => message.Message)));
                if (onRowFailure(failure))
                {
                    continue;
                }

                return row.PassUp<IReadOnlyList<IReadOnlyDictionary<string, object?>>>();
            }

            rows.Add(rowValue!);
        }

        return Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>>.Succeeded(rows);
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<IReadOnlyDictionary<string, object?>> Build(DriverRow driver, SetRunScope scope, CalculationRunState state)
    {
        var record = new Dictionary<string, object?>(driver.Values, System.StringComparer.Ordinal);
        foreach (var value in _derived)
        {
            var computed = value.Compute(Definition.Name, driver, scope);
            if (!computed.HasSucceeded(out var computedValue))
            {
                return computed.PassUp<IReadOnlyDictionary<string, object?>>();
            }

            record[value.Name] = computedValue;
        }

        var results = Formulas(record, state);
        if (!results.HasSucceeded(out var resultsValue))
        {
            return results.PassUp<IReadOnlyDictionary<string, object?>>();
        }

        var context = new OutputRowContext(Definition.Name, record, resultsValue!, scope.Logger);
        var row = new Dictionary<string, object?>(Definition.Columns.Count, System.StringComparer.Ordinal);
        foreach (var column in Definition.Columns)
        {
            row[column.Name] = column.Value(context);
        }

        return !context.Failure.IsSuccess
            ? context.Failure.PassUp<IReadOnlyDictionary<string, object?>>()
            : Result<IReadOnlyDictionary<string, object?>>.Succeeded(row);
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<IReadOnlyDictionary<string, decimal>> Formulas(Dictionary<string, object?> record, CalculationRunState state)
    {
        var computed = new Dictionary<string, decimal>(System.StringComparer.Ordinal);
        if (_columns is null)
        {
            return Result<IReadOnlyDictionary<string, decimal>>.Succeeded(computed);
        }

        var results = new decimal[_columns.EmittedNames.Count];
        if (!_columns.TryEvaluate(record, results, state))
        {
            return _columns.Describe(state).PassUp<IReadOnlyDictionary<string, decimal>>();
        }

        for (var index = 0; index < results.Length; index++)
        {
            computed[_columns.EmittedNames[index]] = results[index];
        }

        return Result<IReadOnlyDictionary<string, decimal>>.Succeeded(computed);
    }
}
