using System;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>
/// The rules every data set that joins its sources (Compound, Federated) keeps: each join states two of the data set's own sources (FDW-5022),
/// a join type that joins (FDW-5099), and the column pairs that type matches on (FDW-6808).
/// </summary>
/// <remarks>
/// Checked when the data set is created or updated and again before a Compound or Federated one is read, so a join to nothing, or by a type
/// that is missing, unknown or joins nothing, or by columns it does not state, is never stored or run. There is no default join type and
/// no assumed pair: a join that states no type is refused, never run as Inner.
/// </remarks>
public static class JoinedDataSetRules
{
    /// <summary>Checks every join's left and right source, its join type, and its column pairs.</summary>
    /// <param name="dataSet">The data set, as it will be saved or as it was read.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>
    /// Success, or the first refusal: a refusal of how the sources combine (<see cref="SourceCombinationRules"/>), <c>JoinSourceNotInDataSet</c>
    /// naming a source that is not one of the data set's, <c>JoinTypeMissing</c>
    /// for a join with no type, <c>JoinTypeNotFound</c> for a type no <see cref="JoinTypes"/> option matches, <c>JoinTypeNotSupported</c>
    /// for an option that joins nothing (None), <c>JoinColumnsMissing</c> for a join on a condition with no column pair,
    /// <c>JoinColumnsNotAllowed</c> for a join that matches no columns and states pairs, or <c>JoinColumnIncomplete</c> for a pair that leaves
    /// a field blank.
    /// </returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result Validate(IJoinedDataSetConfiguration dataSet, ILogger logger)
    {
        // How the sources combine comes first: a join or a union, stated, never neither and never both (FDW-6946).
        var combined = SourceCombinationRules.Validate(dataSet, logger);
        if (!combined.IsSuccess)
            return combined;

        var sources = dataSet.Sources.Select(s => s.SourceName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var join in dataSet.Joins)
        {
            var outside = !sources.Contains(join.LeftSourceName) ? join.LeftSourceName
                : !sources.Contains(join.RightSourceName) ? join.RightSourceName
                : null;
            if (outside is not null)
                return Failure.From(DataSetsResultCodes.ByName("JoinSourceNotInDataSet"), logger, ResultDetails.Create("name", dataSet.Name, "ordinal", join.Ordinal, "source", outside)
                        .With("sources", string.Join(", ", dataSet.Sources.Select(s => s.SourceName))));

            if (JoinTypeRefusal(join.JoinType) is { } refusal)
                return Failure.From(DataSetsResultCodes.ByName(refusal), logger, ResultDetails.Create("name", dataSet.Name, "ordinal", join.Ordinal, "joinType", join.JoinType)
                        .With("joinTypes", string.Join(", ", JoinTypes.All().Where(StatedJoinType.Joins).Select(kind => kind.Name))));

            var columns = Columns(dataSet, join, logger);
            if (!columns.IsSuccess)
                return columns;
        }

        return Result.Succeeded();
    }

    // A join on a condition states at least one pair, each with both its fields; a join of every row with every row states none (FDW-6808).
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result Columns(IJoinedDataSetConfiguration dataSet, DataSetJoinConfiguration join, ILogger logger)
    {
        var matches = StatedJoinType.Of(join.JoinType).RequiresConditions;
        if (matches == (join.Columns.Count == 0))
            return Failure.From(DataSetsResultCodes.ByName(matches ? "JoinColumnsMissing" : "JoinColumnsNotAllowed"), logger, ResultDetails.Create("name", dataSet.Name, "ordinal", join.Ordinal, "joinType", join.JoinType));

        foreach (var pair in join.OrderedColumns())
        {
            var blank = string.IsNullOrWhiteSpace(pair.LeftFieldName) ? "leftField"
                : string.IsNullOrWhiteSpace(pair.RightFieldName) ? "rightField"
                : null;
            if (blank is not null)
                return Failure.From(DataSetsResultCodes.ByName("JoinColumnIncomplete"), logger, ResultDetails.Create("name", dataSet.Name, "ordinal", join.Ordinal, "pair", pair.Ordinal).With("field", blank));
        }

        return Result.Succeeded();
    }

    // The code refusing a join's type, or null when the type joins: on a condition, or every row of both sides (FDW-5099).
    private static string? JoinTypeRefusal(string? joinType)
    {
        if (string.IsNullOrWhiteSpace(joinType))
            return "JoinTypeMissing";

        var kind = StatedJoinType.Of(joinType);
        if (ReferenceEquals(kind, JoinTypes.NotFound))
            return "JoinTypeNotFound";
        return StatedJoinType.Joins(kind) ? null : "JoinTypeNotSupported";
    }
}
