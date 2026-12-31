using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Checks the columns a data set's sources read against the containers they read them from (FDW-8596): a column the container does not have, and a join
/// pair whose two columns are of unlike portable types, are refused with their own codes.
/// </summary>
/// <remarks>
/// <para>
/// Why the container and not the data set's fields: a read fills a field from the column its source maps it to, in the container the source states, so
/// that column is what must exist, and a join compares those columns' values. A source is checked against the container a read opens: its data store,
/// the path its <c>PathValue</c> states and the container its <c>ContainerName</c> states, matched by name as the read matches them.
/// </para>
/// <para>
/// What is not judged here, and why: a source that states no data store or no container, a store that is not there and a path or container the store does
/// not have are refused by the checks of the kind and of the read (FDW-6806, FDW-8270), not by this one. A pair is judged only when both its fields map to
/// container columns whose portable type (<c>FrameworkDataType</c>) is stated; a side that is not such a column cannot be called unlike, and is logged.
/// </para>
/// </remarks>
internal static class DataSetSourceColumns
{
    /// <summary>Checks <paramref name="dataSet"/>'s source columns and join pairs against the containers its sources read.</summary>
    /// <param name="dataSet">The data set about to be written.</param>
    /// <param name="stores">The data store provider the containers are read from.</param>
    /// <param name="logger">The logger the refusals are written to.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>Success when every column is in its container and every judged pair is alike; otherwise the refusal, or the failure of a store read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> Check(
        IDataSetImplementationConfiguration dataSet, IDataStoreConfigurationProvider stores, ILogger<DataSetConfigurationProvider> logger, CancellationToken cancellationToken = default)
    {
        var containers = await Containers(dataSet, stores, logger, cancellationToken).ConfigureAwait(false);
        if (!containers.HasSucceeded(out var containersValue)) return containers.PassUp();

        var columns = MissingColumn(dataSet, containersValue!, logger);
        if (!columns.IsSuccess) return columns;

        var pairs = UnlikePair(dataSet, containersValue!, logger);
        if (!pairs.IsSuccess) return pairs;

        DataSetSourceColumnsLog<DataSetConfigurationProvider>.Checked(logger, dataSet.Name);
        return pairs;
    }

    // The container each source that states a data store and a container reads, by source name: one read of each store, narrowed to the containers its
    // sources state. A store that is not there, and a path or container it does not have, leave the source out; any other failed read is passed up.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IReadOnlyDictionary<string, DataContainerConfiguration>>> Containers(
        IDataSetImplementationConfiguration dataSet, IDataStoreConfigurationProvider stores, ILogger<DataSetConfigurationProvider> logger, CancellationToken cancellationToken)
    {
        var byStore = dataSet.Sources
            .Where(source => !string.IsNullOrWhiteSpace(source.DataStoreName) && !string.IsNullOrWhiteSpace(source.ContainerName))
            .GroupBy(source => source.DataStoreName, StringComparer.Ordinal)
            .ToList();
        DataSetSourceColumnsLog<DataSetConfigurationProvider>.Checking(logger, dataSet.Name, byStore.Count);

        var containers = new Dictionary<string, DataContainerConfiguration>(StringComparer.Ordinal);
        foreach (var store in byStore)
        {
            var found = (await stores.Get(
                store.Key, ConfigurationLevels.WholeAggregate,
                new ChildNarrowing(typeof(DataContainerConfiguration), nameof(DataContainerConfiguration.Name),
                    [.. store.Select(source => source.ContainerName).Distinct(StringComparer.Ordinal)]),
                cancellationToken).ConfigureAwait(false)).NoValueWhenMissing();
            if (!found.HasSucceeded(out var stored))
                return found.PassUp<IReadOnlyDictionary<string, DataContainerConfiguration>>();
            if (stored is null)
                continue;

            foreach (var source in store)
            {
                if (Container(stored, source) is { } container)
                    containers[source.SourceName] = container;
            }
        }

        return Result<IReadOnlyDictionary<string, DataContainerConfiguration>>.Succeeded(containers);
    }

    // The container a read of this source opens: the path its PathValue states and the container its ContainerName states, matched as the read matches them.
    private static DataContainerConfiguration? Container(IDataStoreImplementationConfiguration store, DataSetSourceConfiguration source)
        => store.Paths
            .Where(path => string.Equals(path.Name, source.PathValue, StringComparison.Ordinal))
            .SelectMany(path => path.Containers)
            .FirstOrDefault(candidate => string.Equals(candidate.Name, source.ContainerName, StringComparison.Ordinal));

    // The refusal of the first field a source maps to a column its container does not have; success when every mapped column is there.
    [ReturnsResultCodes(20049)]
    private static Result MissingColumn(
        IDataSetImplementationConfiguration dataSet, IReadOnlyDictionary<string, DataContainerConfiguration> containers, ILogger logger)
    {
        foreach (var source in dataSet.Sources.Where(source => containers.ContainsKey(source.SourceName)))
        {
            var container = containers[source.SourceName];
            foreach (var (field, column) in source.FieldMappings.OrderBy(mapping => mapping.Key, StringComparer.Ordinal))
            {
                if (Column(container, column) is null)
                    return Failure.From(DataSetsResultCodes.ByName("SourceColumnNotInContainer"), logger, ResultDetails.Create("name", dataSet.Name, "source", source.SourceName, "column", column)
                            .With("field", field).With("container", container.Name).With("dataStore", source.DataStoreName));
            }
        }

        return Result.Succeeded();
    }

    // The refusal of the first join column pair whose two columns have different portable types; a pair a side of which is not judged is logged and passed.
    [ReturnsResultCodes(20050)]
    private static Result UnlikePair(
        IDataSetImplementationConfiguration dataSet, IReadOnlyDictionary<string, DataContainerConfiguration> containers, ILogger<DataSetConfigurationProvider> logger)
    {
        foreach (var join in dataSet.JoinsOrNone())
        {
            foreach (var pair in join.OrderedColumns())
            {
                var leftType = PortableType(dataSet, containers, join.LeftSourceName, pair.LeftFieldName);
                var rightType = PortableType(dataSet, containers, join.RightSourceName, pair.RightFieldName);
                if (leftType is null || rightType is null)
                    DataSetSourceColumnsLog<DataSetConfigurationProvider>.PairNotJudged(logger, dataSet.Name, join.Ordinal, pair.Ordinal);
                else if (!string.Equals(leftType, rightType, StringComparison.Ordinal))
                    return Failure.From(DataSetsResultCodes.ByName("JoinColumnTypesUnlike"), logger, ResultDetails.Create("name", dataSet.Name, "ordinal", join.Ordinal, "left", join.LeftSourceName)
                            .With("right", join.RightSourceName).With("pair", pair.Ordinal)
                            .With("leftField", pair.LeftFieldName).With("leftType", leftType)
                            .With("rightField", pair.RightFieldName).With("rightType", rightType));
            }
        }

        return Result.Succeeded();
    }

    // The container column of this name, matched as a read matches it; null when the container does not have it.
    private static DataContainerFieldConfiguration? Column(DataContainerConfiguration container, string column)
        => container.Fields.FirstOrDefault(candidate => string.Equals(candidate.Name, column, StringComparison.Ordinal));

    // The portable type of the container column a source maps this field to; null when the source is not read from a container found above, the field
    // maps to no column there, or the column's portable type is not stated.
    private static string? PortableType(
        IDataSetImplementationConfiguration dataSet, IReadOnlyDictionary<string, DataContainerConfiguration> containers, string sourceName, string field)
    {
        if (!containers.TryGetValue(sourceName, out var container))
            return null;

        return dataSet.Sources.First(candidate => string.Equals(candidate.SourceName, sourceName, StringComparison.Ordinal)).FieldMappings.TryGetValue(field, out var column) && Column(container, column) is { FrameworkDataType: { Length: > 0 } stated }
            ? stated
            : null;
    }
}
