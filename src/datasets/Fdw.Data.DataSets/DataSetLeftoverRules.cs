using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>
/// The one rule that says a change to a data set leaves nothing behind that it cannot keep (FDW-6807): what the data set holds and the kind
/// it becomes has no place for, a join that gives a removed source, and a mapped field the change leaves with no mapping. All of
/// it is refused in one answer that lists each part and how the owner removes it; nothing is dropped.
/// </summary>
/// <remarks>
/// <see cref="DataSetKindMove"/> asks it before a move, and <c>PATCH /datasets/{name}</c> asks it over the data set with the request's own
/// parts already applied, so what the request removes is not left behind. A federation strategy the data set does not state is the configured
/// default, which it does not hold, so it refuses nothing. A field no source mapped before is as it was, and a calculated field reads no
/// column. A source is the same source when its name is the same, which is how an update carries a stored source, so a renamed source is a
/// removed one and a new one.
/// </remarks>
public static class DataSetLeftoverRules
{
    /// <summary>Checks a data set as it is to be saved, as a kind, against the sources it had.</summary>
    /// <param name="stored">The sources the data set had before the change.</param>
    /// <param name="dataSet">The data set with the change applied.</param>
    /// <param name="kind">The kind the data set is saved as: Simple, Compound or Federated.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>Success, or <c>PartsLeftBehind</c> listing every part left behind and how each is removed.</returns>
    public static IGenericResult Validate(
        IReadOnlyCollection<DataSetSourceConfiguration> stored, IDataSetImplementationConfiguration dataSet, string kind, ILogger logger)
    {
        var removed = stored
            .Where(source => !dataSet.Sources.Any(kept => string.Equals(kept.SourceName, source.SourceName, StringComparison.Ordinal)))
            .ToList();

        List<string> left =
        [
            .. Joins(dataSet, kind, removed),
            .. Combination(dataSet, kind),
            .. Federation(dataSet, kind),
            .. Aggregates(dataSet, kind),
            .. UnmappedFields(dataSet, stored),
        ];

        return left.Count == 0
            ? GenericResult.Success()
            : GenericResult.Failure(
                DataSetsResultCodes.ByName("PartsLeftBehind"), logger,
                ResultDetails.Create("name", dataSet.Name, "implementation", kind, "found", string.Join("; ", left)));
    }

    // A data set of one source has no joins; a joined one keeps none that gives a source it no longer has.
    private static IEnumerable<string> Joins(
        IDataSetImplementationConfiguration dataSet, string kind, IReadOnlyCollection<DataSetSourceConfiguration> removed)
    {
        if (Is(kind, SimpleDataSetConfiguration.ImplementationName))
            return dataSet.JoinsOrNone().Select(join => $"{Described(join)}: remove it with joins: []");

        return dataSet.JoinsOrNone()
            .Where(join => Gives(removed, join.LeftSourceName) || Gives(removed, join.RightSourceName))
            .Select(join => $"{Described(join)}, which gives a removed source: send joins without it");
    }

    private static IEnumerable<string> Combination(IDataSetImplementationConfiguration dataSet, string kind) =>
        Is(kind, SimpleDataSetConfiguration.ImplementationName)
        && dataSet.SourceCombinationOrNone() is { } combination && !string.IsNullOrWhiteSpace(combination)
            ? [$"sourceCombination '{combination}': remove it with sourceCombination: \"\""]
            : [];

    // Only a Federated data set has a federation strategy and federation option values.
    private static IEnumerable<string> Federation(IDataSetImplementationConfiguration dataSet, string kind)
    {
        if (Is(kind, FederatedDataSetConfiguration.ImplementationName))
            yield break;

        if (dataSet.FederationStrategyOrNone() is { } strategy && !string.IsNullOrWhiteSpace(strategy))
            yield return $"federationStrategy '{strategy}': remove it with federationStrategy: \"\"";

        var options = dataSet.FederationOptionsOrNone();
        if (options.Count > 0)
        {
            var listed = string.Join(", ", options.Select(option => $"{option.OptionName} = {option.OptionValue}"));
            yield return $"the federation option values {listed}: remove them with federationOptions: []";
        }
    }

    private static IEnumerable<string> Aggregates(IDataSetImplementationConfiguration dataSet, string kind) =>
        !Is(kind, SimpleDataSetConfiguration.ImplementationName) && dataSet.AggregatesOrNone() is { Count: > 0 } aggregates
            ? [$"the aggregates {string.Join(", ", aggregates.Select(aggregate => aggregate.AggregateColumnName))}: remove them with aggregates: []"]
            : [];

    // A change leaves no field that was mapped with no mapping, whatever the kind (FDW-5022): neither by removing the source that mapped it
    // nor by replacing a source's mappings with a list that no longer holds it (FDW-8005).
    private static IEnumerable<string> UnmappedFields(
        IDataSetImplementationConfiguration dataSet, IReadOnlyCollection<DataSetSourceConfiguration> stored)
    {
        foreach (var field in dataSet.Fields.Where(f => f.IsCurrent && !f.IsDeleted && !f.IsCalculated))
        {
            if (dataSet.Sources.Any(source => Maps(source, field.Name)))
                continue;

            if (stored.FirstOrDefault(source => Maps(source, field.Name)) is { } mapper)
                yield return $"field '{field.Name}', mapped by source '{mapper.SourceName}' before this update and by no source after it: map it in the source that holds it, or send fields without it";
        }
    }

    private static string Described(DataSetJoinConfiguration join) =>
        $"the join of {join.LeftSourceName} and {join.RightSourceName} ({join.JoinType})";

    // Join sources are matched without regard to case, as JoinedDataSetRules matches them.
    private static bool Gives(IReadOnlyCollection<DataSetSourceConfiguration> removed, string source) =>
        removed.Any(gone => string.Equals(gone.SourceName, source, StringComparison.OrdinalIgnoreCase));

    // A current mapping of the field, whatever it maps it to: a physical column, a field of another data set or a calculation.
    private static bool Maps(DataSetSourceConfiguration source, string field) =>
        source.Mappings.Any(mapping => mapping.IsCurrent && !mapping.IsDeleted && string.Equals(mapping.LogicalFieldName, field, StringComparison.Ordinal));

    private static bool Is(string kind, string implementation) => string.Equals(kind, implementation, StringComparison.Ordinal);
}
