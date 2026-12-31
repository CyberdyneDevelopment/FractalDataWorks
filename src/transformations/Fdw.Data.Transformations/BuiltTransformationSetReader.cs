using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.Sets;
using Fdw.Services.Calculations.Abstractions.Trees;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.Transformations;

/// <summary>
/// Reads the stored table inputs, derived values and table outputs of a Built transformation into a calculation set
/// definition. It refuses, with a coded result, rows that cannot make a definition; it does not repair them.
/// </summary>
public static class BuiltTransformationSetReader
{
    private const string ColumnRole = "Column";
    private const string WhereRole = "Where";
    private const string CountRole = "Count";

    private static readonly Dictionary<string, Func<BuiltTransformationDerivedConfiguration, DerivedValueDefinition>> Aggregates =
        new(StringComparer.Ordinal)
        {
            ["Sum"] = row => new SumValue(row.Name, row.TableName, row.ColumnName),
            ["Count"] = row => new CountValue(row.Name, row.TableName, row.ColumnName),
            ["Min"] = row => new MinValue(row.Name, row.TableName, row.ColumnName),
            ["Max"] = row => new MaxValue(row.Name, row.TableName, row.ColumnName),
            ["Average"] = row => new AverageValue(row.Name, row.TableName, row.ColumnName),
        };

    /// <summary>Reads the set the stored rows describe.</summary>
    /// <param name="built">The Built transformation as stored.</param>
    /// <param name="limits">The stated limits; the depth limit bounds how far a stored formula is followed.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The definition, or the coded refusal naming what is wrong with the rows.</returns>
    [ReturnsResultCodes(22020, 22027, 91010)]
    public static Result<CalculationSetDefinition> ToDefinition(BuiltTransformationConfiguration built, CalculationLimits limits, ILogger logger)
    {
        var derived = ReadDerived(built, logger);
        if (!derived.HasSucceeded(out var derivedValue))
        {
            return derived.PassUp<CalculationSetDefinition>();
        }

        var outputs = ReadOutputs(built, limits, logger);
        return !outputs.HasSucceeded(out var outputsValue)
            ? outputs.PassUp<CalculationSetDefinition>()
            : Result<CalculationSetDefinition>.Succeeded(new CalculationSetDefinition(built.Name, ReadTables(built), derivedValue!, outputsValue!));
    }

    private static List<TableInputDefinition> ReadTables(BuiltTransformationConfiguration built) =>
    [
        .. built.TableInputs.OrderBy(table => table.ExecutionOrder).Select(table => new TableInputDefinition(
            table.Name,
            [.. built.TableInputColumns
                .Where(column => string.Equals(column.TableName, table.Name, StringComparison.Ordinal))
                .OrderBy(column => column.ExecutionOrder)
                .Select(column => new TableColumnDefinition(column.Name, column.ValueType))])),
    ];

    [ReturnsResultCodes(22027, 91010)]
    private static Result<IReadOnlyList<DerivedValueDefinition>> ReadDerived(BuiltTransformationConfiguration built, ILogger logger)
    {
        var values = new List<DerivedValueDefinition>(built.DerivedValues.Count);
        foreach (var row in built.DerivedValues.OrderBy(candidate => candidate.ExecutionOrder))
        {
            var value = ReadOneDerived(built.Name, row, logger);
            if (!value.HasSucceeded(out var valueValue))
            {
                return value.PassUp<IReadOnlyList<DerivedValueDefinition>>();
            }

            values.Add(valueValue!);
        }

        return Result<IReadOnlyList<DerivedValueDefinition>>.Succeeded(values);
    }

    [ReturnsResultCodes(22027)]
    private static Result<DerivedValueDefinition> ReadOneDerived(string owner, BuiltTransformationDerivedConfiguration row, ILogger logger)
    {
        if (Aggregates.TryGetValue(row.Kind, out var make))
        {
            return Result<DerivedValueDefinition>.Succeeded(make(row));
        }

        if (!string.Equals(row.Kind, "Lookup", StringComparison.Ordinal))
        {
            return Invalid<DerivedValueDefinition>(owner, $"derived value '{row.Name}' has the unknown kind '{row.Kind}'", logger);
        }

        return row.KeyColumn is { } key && row.MatchField is { } match
            ? Result<DerivedValueDefinition>.Succeeded(new LookupValue(row.Name, row.TableName, key, match, row.ColumnName))
            : Invalid<DerivedValueDefinition>(owner, $"lookup '{row.Name}' lacks its key column or the value it searches for", logger);
    }

    [ReturnsResultCodes(22020, 22027, 91010)]
    private static Result<IReadOnlyList<TableOutputDefinition>> ReadOutputs(BuiltTransformationConfiguration built, CalculationLimits limits, ILogger logger)
    {
        var outputs = new List<TableOutputDefinition>(built.TableOutputs.Count);
        foreach (var row in built.TableOutputs.OrderBy(candidate => candidate.ExecutionOrder))
        {
            var output = ReadOneOutput(built, row, limits, logger);
            if (!output.HasSucceeded(out var outputValue))
            {
                return output.PassUp<IReadOnlyList<TableOutputDefinition>>();
            }

            outputs.Add(outputValue!);
        }

        return Result<IReadOnlyList<TableOutputDefinition>>.Succeeded(outputs);
    }

    [ReturnsResultCodes(22020, 22027, 91010)]
    private static Result<TableOutputDefinition> ReadOneOutput(
        BuiltTransformationConfiguration built, BuiltTransformationTableOutputConfiguration row, CalculationLimits limits, ILogger logger)
    {
        var source = ReadSource(built, row, limits, logger);
        if (!source.HasSucceeded(out var sourceValue))
        {
            return source.PassUp<TableOutputDefinition>();
        }

        var columns = ReadColumns(built, row, limits, logger);
        return !columns.HasSucceeded(out var columnsValue)
            ? columns.PassUp<TableOutputDefinition>()
            : Result<TableOutputDefinition>.Succeeded(new TableOutputDefinition(row.Name, sourceValue!, columnsValue!));
    }

    [ReturnsResultCodes(22020, 22027, 91010)]
    private static Result<RowSourceDefinition> ReadSource(
        BuiltTransformationConfiguration built, BuiltTransformationTableOutputConfiguration row, CalculationLimits limits, ILogger logger)
    {
        if (string.Equals(row.RowSource, "Each", StringComparison.Ordinal) && row.SourceTable is { } each)
        {
            var where = Formula(built, row.Name, null, WhereRole, limits, isRequired: false, logger);
            return !where.HasSucceeded(out var whereValue)
                ? where.PassUp<RowSourceDefinition>()
                : Result<RowSourceDefinition>.Succeeded(new EachRowSource(each, whereValue));
        }

        if (string.Equals(row.RowSource, "Count", StringComparison.Ordinal) && row.IndexColumn is { } index)
        {
            var count = Formula(built, row.Name, null, CountRole, limits, isRequired: true, logger);
            return !count.HasSucceeded(out var countValue)
                ? count.PassUp<RowSourceDefinition>()
                : Result<RowSourceDefinition>.Succeeded(new CountSource(countValue!, index, row.SourceTable));
        }

        if (string.Equals(row.RowSource, "EachGroup", StringComparison.Ordinal) && row.SourceTable is { } grouped)
        {
            var by = built.TableOutputGroupColumns
                .Where(column => string.Equals(column.OutputName, row.Name, StringComparison.Ordinal))
                .OrderBy(column => column.Ordinal)
                .Select(column => column.ColumnName)
                .ToList();
            return Result<RowSourceDefinition>.Succeeded(new EachGroupSource(grouped, by));
        }

        return Invalid<RowSourceDefinition>(built.Name, $"output '{row.Name}' has the row source '{row.RowSource}' without what that source needs", logger);
    }

    [ReturnsResultCodes(22020, 22027, 91010)]
    private static Result<IReadOnlyList<OutputColumnDefinition>> ReadColumns(
        BuiltTransformationConfiguration built, BuiltTransformationTableOutputConfiguration output, CalculationLimits limits, ILogger logger)
    {
        var columns = new List<OutputColumnDefinition>();
        foreach (var row in built.TableOutputColumns
            .Where(column => string.Equals(column.OutputName, output.Name, StringComparison.Ordinal))
            .OrderBy(column => column.ExecutionOrder))
        {
            var column = ReadOneColumn(built, row, limits, logger);
            if (!column.HasSucceeded(out var columnValue))
            {
                return column.PassUp<IReadOnlyList<OutputColumnDefinition>>();
            }

            columns.Add(columnValue!);
        }

        return Result<IReadOnlyList<OutputColumnDefinition>>.Succeeded(columns);
    }

    [ReturnsResultCodes(22020, 22027, 91010)]
    private static Result<OutputColumnDefinition> ReadOneColumn(
        BuiltTransformationConfiguration built, BuiltTransformationTableOutputColumnConfiguration row, CalculationLimits limits, ILogger logger)
    {
        if (string.Equals(row.Kind, "Copy", StringComparison.Ordinal) && row.SourceName is { } source)
        {
            return Result<OutputColumnDefinition>.Succeeded(new CopyColumn(row.Name, source));
        }

        if (string.Equals(row.Kind, "Literal", StringComparison.Ordinal))
        {
            return ReadLiteral(built.Name, row, logger);
        }

        if (string.Equals(row.Kind, "Formula", StringComparison.Ordinal))
        {
            var formula = Formula(built, row.OutputName, row.Name, ColumnRole, limits, isRequired: true, logger);
            return !formula.HasSucceeded(out var formulaValue)
                ? formula.PassUp<OutputColumnDefinition>()
                : Result<OutputColumnDefinition>.Succeeded(new FormulaColumn(row.Name, formulaValue!));
        }

        return Invalid<OutputColumnDefinition>(built.Name, $"column '{row.Name}' of output '{row.OutputName}' has the kind '{row.Kind}' without what that kind needs", logger);
    }

    [ReturnsResultCodes(22027)]
    private static Result<OutputColumnDefinition> ReadLiteral(string owner, BuiltTransformationTableOutputColumnConfiguration row, ILogger logger)
    {
        if (row.LiteralText is null)
        {
            return Result<OutputColumnDefinition>.Succeeded(new LiteralColumn(row.Name, null));
        }

        var literalType = row.LiteralType is { } typeName ? LiteralTypes.ByName(typeName) : LiteralTypes.NotFound;
        var literal = ReferenceEquals(literalType, LiteralTypes.NotFound) ? null : literalType.Read(row.LiteralText);
        return literal is null
            ? Invalid<OutputColumnDefinition>(owner, $"column '{row.Name}' of output '{row.OutputName}' states '{row.LiteralText}' as a '{row.LiteralType}', which it is not", logger)
            : Result<OutputColumnDefinition>.Succeeded(new LiteralColumn(row.Name, literal));
    }

    // One formula of a table output; an absent optional formula (a row condition) is null, an absent required one is a refusal.
    [ReturnsResultCodes(22020, 91010)]
    private static Result<CalculationNode?> Formula(
        BuiltTransformationConfiguration built, string output, string? column, string role, CalculationLimits limits, bool isRequired, ILogger logger)
    {
        var pieces = built.TableOutputNodes
            .Where(row => string.Equals(row.OutputName, output, StringComparison.Ordinal)
                && string.Equals(row.Role, role, StringComparison.Ordinal)
                && string.Equals(row.ColumnName, column, StringComparison.Ordinal))
            .Cast<IBuiltFormulaNodeRow>()
            .ToList();
        if (pieces.Count == 0 && !isRequired)
        {
            return Result<CalculationNode?>.NoValue();
        }

        var tree = BuiltFormulaTrees.Read(built.Name, string.Join('/', new[] { output, column is { } named ? named : role.ToLowerInvariant() }), pieces, limits.MaxDepth, logger);
        return !tree.HasSucceeded(out var treeValue) ? tree.PassUp<CalculationNode?>() : treeValue is null ? Result<CalculationNode?>.NoValue() : Result<CalculationNode?>.Succeeded(treeValue);
    }

    [ReturnsResultCodes(22027)]
    private static Result<T> Invalid<T>(string owner, string reason, ILogger logger) =>
        SetFailure.Of<T>("SetDefinitionInvalid", logger, owner, reason);
}
