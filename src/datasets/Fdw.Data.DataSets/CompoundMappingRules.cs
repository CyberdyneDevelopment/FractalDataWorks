using System;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>
/// The one rule that says a Compound data set's field mappings name every column its joined query reads (FDW-5022): checked when the
/// data set is created or updated, and again when it is read.
/// </summary>
/// <remarks>
/// A Compound data set reads every stored field from the one source that maps it and joins on columns its sources map. A field no source
/// maps, a field two sources map, or a join column its source does not map would make the read guess which source or which column it
/// meant. Nothing is guessed (the no-fallbacks rule: "No tree-walking guesser. No 'I'll figure out which key' picker"), so each is refused
/// with its own code, naming the field and the source.
/// </remarks>
public static class CompoundMappingRules
{
    /// <summary>Checks that every stored field is mapped by exactly one source and every join column by its own source.</summary>
    /// <param name="dataSet">The Compound data set, as it will be saved or as it was read.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>
    /// Success, or the first refusal: <c>JoinSourceNotInDataSet</c> (<see cref="JoinedDataSetRules"/>), <c>CompoundFieldNotMapped</c>,
    /// <c>CompoundFieldMappedTwice</c> or <c>CompoundJoinColumnNotMapped</c>.
    /// </returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result Validate(ICompoundDataSetConfiguration dataSet, ILogger logger)
    {
        var sources = JoinedDataSetRules.Validate(dataSet, logger);
        if (!sources.IsSuccess)
            return sources;

        // A union reads every field from every source, which SourceCombinationRules has checked, and has no joins (FDW-6946).
        if (SourceCombinationRules.IsUnion(dataSet))
            return Result.Succeeded();

        var fields = Fields(dataSet, logger);
        return !fields.IsSuccess ? fields : Joins(dataSet, logger);
    }

    [ReturnsResultCodeRange(20018, 20019)]
    private static Result Fields(ICompoundDataSetConfiguration dataSet, ILogger logger)
    {
        foreach (var field in dataSet.Fields.Where(f => f.IsCurrent && !f.IsDeleted && !f.IsCalculated))
        {
            var mappedBy = dataSet.Sources.Where(source => source.FieldMappings.ContainsKey(field.Name)).Select(source => source.SourceName).ToList();
            if (mappedBy.Count == 0)
                return Failure.From(DataSetsResultCodes.ByName("CompoundFieldNotMapped"), logger, ResultDetails.Create("name", dataSet.Name, "field", field.Name, "sources", string.Join(", ", dataSet.Sources.Select(s => s.SourceName))));

            if (mappedBy.Count > 1)
                return Failure.From(DataSetsResultCodes.ByName("CompoundFieldMappedTwice"), logger, ResultDetails.Create("name", dataSet.Name, "field", field.Name, "firstSource", mappedBy[0]).With("secondSource", mappedBy[1]));
        }

        return Result.Succeeded();
    }

    // A join whose source is not one of the data set's, or whose type does not join, was refused by JoinedDataSetRules; this checks only the
    // columns, and only of a join on a condition: a join of every row with every row (Cross) reads none (FDW-5099).
    [ReturnsResultCodes(20020)]
    private static Result Joins(ICompoundDataSetConfiguration dataSet, ILogger logger)
    {
        foreach (var join in dataSet.Joins.Where(candidate => StatedJoinType.Of(candidate.JoinType).RequiresConditions))
        {
            foreach (var pair in join.OrderedColumns())
            {
                if (Unmapped(dataSet, join.LeftSourceName, pair.LeftFieldName))
                    return JoinColumnNotMapped(dataSet, join, join.LeftSourceName, pair.LeftFieldName, logger);

                if (Unmapped(dataSet, join.RightSourceName, pair.RightFieldName))
                    return JoinColumnNotMapped(dataSet, join, join.RightSourceName, pair.RightFieldName, logger);
            }
        }

        return Result.Succeeded();
    }

    // Whether one of the data set's sources has the column unmapped. A source that is not the data set's was refused by JoinedDataSetRules.
    private static bool Unmapped(ICompoundDataSetConfiguration dataSet, string sourceName, string field) =>
        dataSet.Sources.FirstOrDefault(s => string.Equals(s.SourceName, sourceName, StringComparison.OrdinalIgnoreCase)) is { } source
        && !source.FieldMappings.ContainsKey(field);

    [ReturnsResultCodes(20020)]
    private static Result JoinColumnNotMapped(
        ICompoundDataSetConfiguration dataSet, DataSetJoinConfiguration join, string source, string field, ILogger logger) =>
        Failure.From(DataSetsResultCodes.ByName("CompoundJoinColumnNotMapped"), logger, ResultDetails.Create("name", dataSet.Name, "leftSource", join.LeftSourceName, "rightSource", join.RightSourceName)
                .With("source", source).With("field", field));
}
