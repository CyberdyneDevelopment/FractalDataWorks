using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.RowQuery;

/// <summary>
/// Validates that no filter condition and no join key compares a date that carries a time zone offset with one that carries none (FDW-10361).
/// </summary>
/// <remarks>
/// Which moment a date without an offset is cannot be known, and no time zone is assumed, so the query is refused before a row is matched.
/// <see cref="RecordRowMatcher"/> answers a plain true or false, so a caller that matches rows itself asks this first; the matcher throws on such a pair.
/// </remarks>
public static class RecordOffsetValidator
{
    /// <summary>Validates every condition of a filter against the values of the column it reads.</summary>
    /// <param name="filter">The filter, of a shape <see cref="RecordQueryValidator"/> accepts; null compares nothing.</param>
    /// <param name="rowsOf">Gives the rows a condition's qualifier reads: those of the queried container for null, else those of the container it gives.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Success; or the refusal, with the field and the operator.</returns>
    [ReturnsResultCodes(21005)]
    public static Result ValidateFilter(
        IFilterNode? filter, Func<string?, IEnumerable<IReadOnlyDictionary<string, object?>>> rowsOf, ILogger logger)
    {
        foreach (var condition in filter is null ? [] : FilterNodeKinds.Conditions(filter))
        {
            var (qualifier, column) = QualifiedColumn.Split(condition.PropertyName);
            foreach (var actual in Values(rowsOf(qualifier), column))
            {
                var comparable = FilterOffsets.Check(condition, actual, logger);
                if (!comparable.IsSuccess)
                    return comparable;
            }
        }

        return Result.Succeeded();
    }

    /// <summary>Validates the key columns a join compares.</summary>
    /// <param name="conditions">The join's column pairs.</param>
    /// <param name="sourceRows">The rows the join starts from.</param>
    /// <param name="joinedRows">The rows of the joined container.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Success; or the refusal, with the column the join starts from.</returns>
    [ReturnsResultCodes(21005)]
    public static Result ValidateJoin(
        IReadOnlyList<(string LeftField, string RightField)> conditions,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> sourceRows,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> joinedRows,
        ILogger logger)
    {
        foreach (var (leftField, rightField) in conditions)
        {
            if (MixesOffsets(Values(sourceRows, leftField), Values(joinedRows, rightField)))
                return FilterOffsets.Refused(leftField, "join", logger);
        }

        return Result.Succeeded();
    }

    // Two texts compare as text, so a pair counts only when at least one side is a date value. A column with no date value is not read as dates.
    private static bool MixesOffsets(List<object> left, List<object> right)
    {
        if (!left.Concat(right).Any(value => value is not string && FilterMomentKinds.Read(value) is not null))
            return false;

        var joined = Samples(right);
        return Samples(left).Any(value => joined.Any(other => FilterValueComparer.EqualityMixesOffsets(value, other)));
    }

    // One value of each sort a date can be here: a text or not, with an offset or without. The rest of a column compares as these do.
    private static List<object> Samples(List<object> values) =>
        [.. values.Select(value => (Value: value, Moment: FilterMomentKinds.Read(value)))
            .Where(read => read.Moment is not null)
            .DistinctBy(read => (read.Value is string, read.Moment?.CarriesOffset))
            .Select(read => read.Value)];

    private static List<object> Values(IEnumerable<IReadOnlyDictionary<string, object?>> rows, string column) =>
        [.. rows.Select(row => row.TryGetValue(column, out var value) ? value : null).OfType<object>()];
}
