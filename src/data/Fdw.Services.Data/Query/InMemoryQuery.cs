using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.RestEndpoints.Query;

/// <summary>
/// Applies the part of a <see cref="QueryPlan"/> the store cannot run: a filter and an ordering over rows already read, then
/// the page (FDW-1045).
/// </summary>
/// <remarks>
/// Each operator decides its own match (<see cref="FilterOperatorBase.Matches"/>), so a value is judged here as it is in
/// every other in-memory reader: numbers by value, text without regard to case. A missing value matches no operator that
/// needs one, which is what a store does with a null, so the same filter keeps the same rows on either side of the read.
/// A date that carries a time zone offset is never compared with one that carries none: the filter or the sort fails (FDW-10361).
/// </remarks>
public static class InMemoryQuery
{
    private static readonly IComparer<object?> ValueOrder = new NullsFirst();

    /// <summary>Filters, orders and pages the rows a plan read.</summary>
    /// <param name="rows">The rows the store handed over.</param>
    /// <param name="plan">The plan whose in-memory parts to apply.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The page: <see cref="QueryPlan.Skip"/> rows skipped and at most one past <see cref="QueryPlan.Take"/> kept, so a following page can be reported; or the refusal of a comparison of dates that mixes offset and none.</returns>
    [ReturnsResultCodes(21005, 91010)]
    public static Result<List<Dictionary<string, object?>>> Apply(IEnumerable<Dictionary<string, object?>> rows, QueryPlan plan, ILogger logger)
    {
        var shaped = Shape(rows.Select(row => new Dictionary<string, object?>(row, StringComparer.OrdinalIgnoreCase)), plan.InMemoryFilter, plan.InMemoryOrdering, logger);
        return !shaped.HasSucceeded(out var ordered) || ordered is null
            ? shaped
            : Result<List<Dictionary<string, object?>>>.Succeeded([.. ordered.Skip(plan.Skip).Take(plan.Take + 1)]);
    }

    /// <summary>Whether a row satisfies a filter tree.</summary>
    /// <param name="row">The row, keyed by field name.</param>
    /// <param name="node">The filter node.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>
    /// True when the row satisfies it; or the refusal of a filter that would compare a date that carries a time zone offset with one that carries none.
    /// Every condition is checked, so the refusal does not depend on the order in which an AND or an OR is judged.
    /// </returns>
    [ReturnsResultCodes(21005, 91010)]
    public static Result<bool> Matches(IReadOnlyDictionary<string, object?> row, IFilterNode node, ILogger logger)
    {
        foreach (var condition in FilterNodeKinds.Conditions(node))
        {
            var comparable = FilterOffsets.Check(condition, row.TryGetValue(condition.PropertyName, out var actual) ? actual : null, logger);
            if (!comparable.IsSuccess)
                return comparable.PassUp<bool>();
        }

        return Result<bool>.Succeeded(FilterNodeKinds.Matches(node, condition => Satisfies(row, condition)));
    }

    /// <summary>Keeps the rows that satisfy a filter tree.</summary>
    /// <typeparam name="TRow">The kind of row.</typeparam>
    /// <param name="rows">The rows.</param>
    /// <param name="valuesOf">Gives a row's values, keyed by field name.</param>
    /// <param name="node">The filter node, or null to keep every row.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The rows kept, in order; or the first refusal, as <see cref="Matches"/> gives it.</returns>
    [ReturnsResultCodes(21005, 91010)]
    public static Result<List<TRow>> Kept<TRow>(
        IEnumerable<TRow> rows, Func<TRow, IReadOnlyDictionary<string, object?>> valuesOf, IFilterNode? node, ILogger logger)
    {
        if (node is null)
            return Result<List<TRow>>.Succeeded([.. rows]);

        var kept = new List<TRow>();
        foreach (var row in rows)
        {
            var matches = Matches(valuesOf(row), node, logger);
            if (!matches.HasSucceeded(out var isKept))
                return matches.PassUp<List<TRow>>();
            if (isKept)
                kept.Add(row);
        }

        return Result<List<TRow>>.Succeeded(kept);
    }

    /// <summary>Filters rows and then orders them.</summary>
    /// <param name="rows">The rows, keyed by field name.</param>
    /// <param name="filter">The filter node, or null to keep every row.</param>
    /// <param name="ordering">The ordering, or null to leave the rows in the order they came.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The rows; or the refusal of a comparison of dates that mixes offset and none.</returns>
    [ReturnsResultCodes(21005, 91010)]
    internal static Result<List<Dictionary<string, object?>>> Shape(
        IEnumerable<Dictionary<string, object?>> rows, IFilterNode? filter, IOrderingExpression? ordering, ILogger logger)
    {
        var kept = Kept(rows, row => row, filter, logger);
        return ordering is null || !kept.HasSucceeded(out var matching) || matching is null ? kept : Sort(matching, ordering, logger);
    }

    private static bool Satisfies(IReadOnlyDictionary<string, object?> row, IFilterCondition condition)
    {
        if (condition.Operator is not FilterOperatorBase op)
            throw new InvalidOperationException($"Operator '{condition.Operator.Name}' cannot be applied in memory; only registered filter operators can.");

        row.TryGetValue(condition.PropertyName, out var actual);
        return (actual is not null || !op.RequiresValue) && op.Matches(actual, condition.Value);
    }

    [ReturnsResultCodes(21005, 91010)]
    private static Result<List<Dictionary<string, object?>>> Sort(List<Dictionary<string, object?>> rows, IOrderingExpression ordering, ILogger logger)
    {
        if (ordering.OrderedFields.Select(field => field.PropertyName).FirstOrDefault(name => MixesOffsets(rows, name)) is { } mixed)
            return FilterOffsets.Refused(mixed, "sort", logger).PassUp<List<Dictionary<string, object?>>>();

        IOrderedEnumerable<Dictionary<string, object?>>? ordered = null;
        foreach (var field in ordering.OrderedFields)
        {
            var name = field.PropertyName;
            var descending = ReferenceEquals(field.Direction, SortDirections.ByName("Descending"));
            object? Key(Dictionary<string, object?> row) => row.TryGetValue(name, out var value) ? value : null;

            ordered = ordered is null
                ? (descending ? rows.OrderByDescending(Key, ValueOrder) : rows.OrderBy(Key, ValueOrder))
                : (descending ? ordered.ThenByDescending(Key, ValueOrder) : ordered.ThenBy(Key, ValueOrder));
        }

        return Result<List<Dictionary<string, object?>>>.Succeeded(ordered is null ? rows : [.. ordered]);
    }

    // Whether the date values of a field, texts left out, include one that carries an offset and one that carries none.
    private static bool MixesOffsets(List<Dictionary<string, object?>> rows, string field)
        => rows.Select(row => row.TryGetValue(field, out var value) && value is not string ? FilterMomentKinds.Read(value) : null)
            .OfType<FilterMoment>()
            .Select(moment => moment.CarriesOffset)
            .Distinct()
            .Skip(1)
            .Any();

    // A missing value sorts first when ascending and last when descending, as SQL Server sorts a null. The comparison of two
    // values is the operators' own, so a number is ordered by value and text without regard to case. A text that reads as a date
    // with an offset, beside one without, is ordered as text: Sort has refused such a pair of date values.
    private sealed class NullsFirst : IComparer<object?>
    {
        public int Compare(object? x, object? y)
            => x is null ? (y is null ? 0 : -1) : y is null ? 1
                : FilterValueComparer.MixesOffsets(x, y) ? string.Compare(FilterValueComparer.AsText(x), FilterValueComparer.AsText(y), StringComparison.OrdinalIgnoreCase)
                : FilterValueComparer.Compare(x, y);
    }
}
