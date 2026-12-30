using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Results.Abstractions;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging;
using Fdw.Services.Connections;

namespace Fdw.Services.Data;

/// <summary>Reads the sources of a Graph data set draft through the data set and data store configuration providers (FDW-5290).</summary>
/// <remarks>
/// Each distinct name is one read of the row and its direct children, which is all the check needs: whether it exists, whether it is an abstract
/// Graph data set, and the names it reads. A name that does not exist is an empty read of the provider, not a failure.
/// </remarks>
public sealed class GraphDataSetSources : IGraphDataSetSources
{
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly IDataStoreConfigurationProvider _dataStores;

    /// <summary>Initializes a new instance of the <see cref="GraphDataSetSources"/> class.</summary>
    /// <param name="dataSets">The data set domain's configuration provider.</param>
    /// <param name="dataStores">The data store domain's configuration provider.</param>
    public GraphDataSetSources(IDataSetConfigurationProvider dataSets, IDataStoreConfigurationProvider dataStores)
    {
        _dataSets = dataSets;
        _dataStores = dataStores;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<string, GraphDataSetSourceFacts>>> DataSets(
        IReadOnlyCollection<string> names, CancellationToken cancellationToken = default)
    {
        var facts = new Dictionary<string, GraphDataSetSourceFacts>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var read = await GraphDataSetDefinitions.Read(_dataSets, name, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue))
            {
                return read.PassUp<IReadOnlyDictionary<string, GraphDataSetSourceFacts>>();
            }

            facts[name] = readValue is { } found
                ? new GraphDataSetSourceFacts(true, found is IGraphDataSetConfiguration graph && !graph.IsBound(), GraphDataSetNestedReads.Of(found), found.Id)
                : new GraphDataSetSourceFacts(false, false, []);
        }

        return Result<IReadOnlyDictionary<string, GraphDataSetSourceFacts>>.Succeeded(facts);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlySet<string>>> DataStores(
        IReadOnlyCollection<string> names, CancellationToken cancellationToken = default)
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var read = await _dataStores.Get(name, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue))
            {
                return read.PassUp<IReadOnlySet<string>>();
            }

            if (readValue is not null)
            {
                existing.Add(name);
            }
        }

        return Result<IReadOnlySet<string>>.Succeeded(existing);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<string, IReadOnlyList<GraphDataSetFieldFact>>>> Fields(
        IReadOnlyCollection<string> names, CancellationToken cancellationToken = default)
    {
        var answer = new Dictionary<string, IReadOnlyList<GraphDataSetFieldFact>>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var read = await _dataSets.Get(name, ConfigurationLevels.Children, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue))
            {
                return read.PassUp<IReadOnlyDictionary<string, IReadOnlyList<GraphDataSetFieldFact>>>();
            }

            if (readValue is { } found)
            {
                answer[name] = [.. found.Fields.Where(field => !field.IsDeleted).OrderBy(field => field.Ordinal).Select(field => new GraphDataSetFieldFact(field.Name, field.TypeName))];
            }
        }

        return Result<IReadOnlyDictionary<string, IReadOnlyList<GraphDataSetFieldFact>>>.Succeeded(answer);
    }

    /// <inheritdoc />
    /// <remarks>
    /// One read of the data store narrowed on the container names, as the data store provider reads the containers it builds (FDW-4328): the store's own
    /// stored rows, never its connection. A store that is not there answers no container; any other failure of the read is the answer.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<string, IReadOnlyList<string>>>> Containers(
        string dataStore, IReadOnlyCollection<string> names, CancellationToken cancellationToken = default)
    {
        var read = await _dataStores.Get(
            dataStore,
            ConfigurationLevels.WholeAggregate,
            new ChildNarrowing(typeof(DataContainerConfiguration), nameof(DataContainerConfiguration.Name), [.. names.Distinct(StringComparer.OrdinalIgnoreCase)]), ConfigurationReadOptions.WithoutFilledMembers,
            cancellationToken).ConfigureAwait(false);
        var found = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        if (!read.HasSucceeded(out var readValue))
        {
            // Why only an absent store is no failure: the check judges a data store that is not there apart, so it holds no container here; any other failure of the read is the answer.
            return FailureCategory.IsMissing(read)
                ? Answer(found)
                : read.PassUp<IReadOnlyDictionary<string, IReadOnlyList<string>>>();
        }

        // Why every path is kept and none is picked: the data layer makes a container name unique within a PATH (UX_DataContainer_DataPathId_Name_Current), not within a store, so
        // one name can be held in two paths and the check says so (GraphDataSetContainerAmbiguous) instead of choosing one.
        foreach (var path in readValue?.Paths ?? [])
        {
            foreach (var container in path.Containers)
            {
                if (!found.TryGetValue(container.Name, out var paths))
                {
                    paths = [];
                    found[container.Name] = paths;
                }

                paths.Add(path.Name);
            }
        }

        return Answer(found);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The same narrowed read of the data store as <see cref="Containers"/>, kept whole with the container's own fields (FDW-5523). A path that is stated picks that path; no path and one
    /// path holding the name is that one; no path and the name in several paths is a failure, never a pick. The type of a field is its portable type, <c>FrameworkDataType</c>, the vocabulary
    /// a data set field's type uses; where nobody has stated it the field has no type, which is what it is, not a substitute.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<GraphDataSetFieldFact>>> ContainerFields(
        string component, string dataStore, string? path, string container, ILogger logger, CancellationToken cancellationToken = default)
    {
        var details = ResultDetails.Create("component", component, "dataStore", dataStore, "container", container);
        var read = await _dataStores.Get(
            dataStore,
            ConfigurationLevels.WholeAggregate,
            new ChildNarrowing(typeof(DataContainerConfiguration), nameof(DataContainerConfiguration.Name), [container]), ConfigurationReadOptions.WithoutFilledMembers,
            cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            return FailureCategory.IsMissing(read)
                ? Failure.From(DataServiceResultCodes.ByName("ContainerFieldsStoreNotFound"), logger, details)
                : read.PassUp<IReadOnlyList<GraphDataSetFieldFact>>();
        }

        // Why a store that comes back empty is a store not found: a store that is not there is answered as no store, as it is for Containers.
        if (readValue is null)
        {
            return Failure.From(DataServiceResultCodes.ByName("ContainerFieldsStoreNotFound"), logger, details);
        }

        var held = readValue.Paths
            .SelectMany(storePath => storePath.Containers.Where(candidate => string.Equals(candidate.Name, container, StringComparison.OrdinalIgnoreCase)).Select(candidate => (Path: storePath.Name, Container: candidate)))
            .ToList();
        if (held.Count == 0)
        {
            return Failure.From(DataServiceResultCodes.ByName("ContainerFieldsNotFound"), logger, details);
        }

        // Why no pick: the data layer makes a container name unique within a PATH, not within a store, so a name held in several paths with none stated is the caller's to settle.
        var chosen = held;
        if (!string.IsNullOrEmpty(path))
        {
            chosen = [.. held.Where(candidate => string.Equals(candidate.Path, path, StringComparison.OrdinalIgnoreCase))];
            if (chosen.Count == 0)
            {
                return Failure.From(DataServiceResultCodes.ByName("ContainerFieldsInOtherPath"), logger, details.With("path", path).With("foundPath", string.Join(", ", held.Select(candidate => candidate.Path))));
            }
        }
        else if (held.Count > 1)
        {
            return Failure.From(DataServiceResultCodes.ByName("ContainerFieldsAmbiguous"), logger, details.With("paths", string.Join(", ", held.Select(candidate => candidate.Path))));
        }

        return Result<IReadOnlyList<GraphDataSetFieldFact>>.Succeeded([.. chosen[0].Container.Fields.Where(field => !field.IsDeleted).OrderBy(field => field.Ordinal).Select(field => new GraphDataSetFieldFact(field.Name, field.FrameworkDataType))]);
    }

    [ReturnsResultCodes]
    private static Result<IReadOnlyDictionary<string, IReadOnlyList<string>>> Answer(Dictionary<string, List<string>> found) =>
        Result<IReadOnlyDictionary<string, IReadOnlyList<string>>>.Succeeded(found.ToDictionary(entry => entry.Key, entry => (IReadOnlyList<string>)[.. entry.Value.Distinct(StringComparer.OrdinalIgnoreCase)], StringComparer.OrdinalIgnoreCase));
}
