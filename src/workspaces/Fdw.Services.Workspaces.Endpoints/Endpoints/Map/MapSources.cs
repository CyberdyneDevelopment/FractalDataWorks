using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>The domain providers a map reads through, and the paging that streams a domain's members out of them.</summary>
/// <remarks>
/// Every read goes through the owning domain's provider: the rows come back as the domain's own current members, read
/// as the caller, so row-level security narrows the map to what the caller may see. A page composes one member at a
/// time as it is enumerated, so a response holds one composed member, not the estate.
/// </remarks>
internal sealed class MapSources
{
    /// <summary>How many members one page of a domain read holds.</summary>
    public const int PageSize = 200;

    /// <summary>Initializes the providers.</summary>
    /// <param name="dataSets">The data set domain.</param>
    /// <param name="dataStores">The data store domain.</param>
    /// <param name="pipelines">The pipeline domain.</param>
    /// <param name="pipelineRecords">The pipeline domain's table as a list; the pipeline provider's own interface cannot state it.</param>
    /// <param name="variations">The data set variation domain.</param>
    /// <param name="categories">The category domain, whose DataSet tree names the path of the category a data set sits under.</param>
    public MapSources(
        IDataSetConfigurationProvider dataSets,
        IDataStoreConfigurationProvider dataStores,
        IPipelineConfigurationProvider pipelines,
        IDomainRecordProvider<DomainConfiguration> pipelineRecords,
        IDataSetVariationConfigurationProvider variations,
        ICategoryConfigurationProvider categories)
    {
        DataSets = dataSets;
        DataStores = dataStores;
        Pipelines = pipelines;
        PipelineRecords = pipelineRecords;
        Variations = variations;
        Categories = categories;
    }

    /// <summary>
    /// Gets where the configuration gateway is found, whose kept values hold every member of a domain between requests, or null for sources that keep nothing.
    /// </summary>
    public IConfigurationGatewayProvider? Gateways { get; private init; }

    /// <summary>The same sources, keeping what they read of a whole domain in the configuration gateway.</summary>
    /// <param name="gateways">Where the configuration gateway is found.</param>
    /// <returns>Sources that read through the same providers.</returns>
    public MapSources KeptBy(IConfigurationGatewayProvider gateways)
        => new(DataSets, DataStores, Pipelines, PipelineRecords, Variations, Categories) { Gateways = gateways };

    /// <summary>Gets the data set domain.</summary>
    public IDataSetConfigurationProvider DataSets { get; }

    /// <summary>Gets the data store domain.</summary>
    public IDataStoreConfigurationProvider DataStores { get; }

    /// <summary>Gets the pipeline domain.</summary>
    public IPipelineConfigurationProvider Pipelines { get; }

    /// <summary>Gets the data set variation domain.</summary>
    public IDataSetVariationConfigurationProvider Variations { get; }

    /// <summary>Gets the category domain.</summary>
    public ICategoryConfigurationProvider Categories { get; }

    /// <summary>Reads the DataSet category tree, once, for a map or lineage read that names its data sets' category paths.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="logger">The logger a stored tree that is not sound is reported through.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The tree, or the failure that says why the read failed or the stored nodes do not make a tree.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<CategoryTree>> DataSetCategories<TOwner>(ILogger<TOwner> logger, CancellationToken ct)
        => CategoryTrees.Load(Categories, DataSetCategoryConfiguration.ImplementationName, logger, ct);

    /// <summary>Gets the data set domain table as a list: names and ids read from the domain row alone, no data set composed.</summary>
    public IDomainRecordProvider<DomainConfiguration> DataSetRecords => DataSets;

    /// <summary>Gets the pipeline domain table as a list: names and ids read from the domain row alone, no pipeline composed.</summary>
    public IDomainRecordProvider<DomainConfiguration> PipelineRecords { get; }

    /// <summary>Takes the member out of a read of one named or identified member.</summary>
    /// <typeparam name="T">The domain's implementation contract.</typeparam>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="read">The result of the read.</param>
    /// <param name="kind">The kind of the object that was asked for.</param>
    /// <param name="reference">The name or id it was asked for by.</param>
    /// <param name="namedBy">What named it.</param>
    /// <param name="state">Receives a failed read, or counts a reference to nothing.</param>
    /// <param name="logger">Records the reference that named nothing.</param>
    /// <returns>The member, or nothing when the read failed (recorded on <paramref name="state"/> as the outcome) or the object is not there (counted as unresolved).</returns>
    /// <remarks>
    /// A domain answers a read of a member that does not exist with success and no value: a real answer, not an error.
    /// Something that names an object no longer there, such as a pipeline naming a deleted data set, is left off the map and
    /// counted, not guessed at and not allowed to fail the whole map.
    /// </remarks>
    public static T? Resolve<T, TOwner>(
        Result<T> read, string kind, string reference, string namedBy, MapState state, ILogger<TOwner> logger)
        where T : class
    {
        if (!read.HasSucceeded(out var readValue))
        {
            state.Fail(read.PassUp());
            return null;
        }

        if (readValue is { } member) return member;

        state.NoteUnresolved();
        WorkspaceMapLog<TOwner>.ReferenceUnresolved(logger, kind, reference, namedBy);
        return null;
    }

    /// <summary>Streams every member of a domain, from the members the gateway keeps for the caller when it keeps them.</summary>
    /// <remarks>
    /// The map and the lineage of everything each walk the whole estate, and a page that draws both asks for them together: the members are read once for the two
    /// and kept, under the caller's own partition, until something they were read from is written. Members that are not kept are streamed a page at a time.
    /// </remarks>
    /// <typeparam name="T">The domain's member.</typeparam>
    /// <param name="kind">The kind of member, which names what is kept.</param>
    /// <param name="read">Reads one page.</param>
    /// <param name="state">Receives a failure.</param>
    /// <param name="ct">The cancellation token.</param>
    public async IAsyncEnumerable<T> Every<T>(
        string kind,
        Func<int, int, CancellationToken, Task<Result<ConfigurationPage<T>>>> read,
        MapState state,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (Keeper() is not { } keeper)
        {
            await foreach (var member in Pages(read, state, ct).WithCancellation(ct).ConfigureAwait(false))
                yield return member;
            yield break;
        }

        // An estate with no member is kept as a read that found nothing is: the gateway decides, by the host's setting and the caller's session.
        var members = await keeper.Derive(string.Concat("map|", kind), () => ReadAll(read, ct), _ => true, ct).ConfigureAwait(false);
        if (!members.HasSucceeded(out var membersValue) || membersValue is not { } found)
        {
            state.Fail(members.PassUp());
            yield break;
        }

        foreach (var member in found)
            yield return member;
    }

    /// <summary>Reads a data store by name, to a depth, from the one the gateway keeps for the caller when it keeps it.</summary>
    /// <param name="name">The data store's name.</param>
    /// <param name="levels">How many levels of children to read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The data store, a success with none when there is none of that name, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataStoreImplementationConfiguration>> Store(string name, int levels, CancellationToken ct)
    {
        if (Keeper() is not { } keeper)
            return await DataStores.Get(name, levels, ct).ConfigureAwait(false);

        // Kept as a list of at most one, so that a store that is not there is an answer of its own and not a value that is missing.
        var held = await keeper.Derive(
            string.Create(CultureInfo.InvariantCulture, $"map|{MapKinds.DataStore}|{levels}|{name}"), () => ReadStore(name, levels, ct), _ => true, ct).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue) || heldValue is not { } stores)
            return held.PassUp<IDataStoreImplementationConfiguration>();

        return stores.Count == 0
            ? Result<IDataStoreImplementationConfiguration>.NoValue()
            : Result<IDataStoreImplementationConfiguration>.Succeeded(stores[0]);
    }

    // The platform connection's gateway, when these sources keep and that gateway offers to. A domain a host puts on another connection is read through another
    // gateway, so this one records no read of it and keeps nothing.
    private IDerivedConfigurationCache? Keeper()
        => Gateways?.Get(PlatformConnection.Name) is { } gateway && gateway.HasSucceeded(out var gatewayValue) && gatewayValue is IDerivedConfigurationCache keeper
            ? keeper
            : null;

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IReadOnlyList<T>>> ReadAll<T>(
        Func<int, int, CancellationToken, Task<Result<ConfigurationPage<T>>>> read, CancellationToken ct)
    {
        var state = new MapState();
        var members = new List<T>();
        await foreach (var member in Pages(read, state, ct).WithCancellation(ct).ConfigureAwait(false))
            members.Add(member);

        return !state.Outcome.IsSuccess
            ? state.Outcome.PassUp<IReadOnlyList<T>>()
            : Result<IReadOnlyList<T>>.Succeeded(members);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<IDataStoreImplementationConfiguration>>> ReadStore(string name, int levels, CancellationToken ct)
    {
        var read = await DataStores.Get(name, levels, ct).ConfigureAwait(false);
        return read.HasSucceeded(out var readValue) && readValue is { } store
            ? Result<IReadOnlyList<IDataStoreImplementationConfiguration>>.Succeeded([store])
            : read.IsNone
                ? Result<IReadOnlyList<IDataStoreImplementationConfiguration>>.Succeeded([])
                : read.PassUp<IReadOnlyList<IDataStoreImplementationConfiguration>>();
    }

    /// <summary>Reads a graph pipeline whole, because the data sets it reads and writes are named in its components; any other pipeline is returned as it is.</summary>
    /// <param name="pipeline">The pipeline as the scope read it.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The pipeline with its components, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IPipelineImplementationConfiguration>> Whole(IPipelineImplementationConfiguration pipeline, CancellationToken ct)
    {
        if (pipeline is not GraphPipelineConfiguration graph || graph.Components.Count > 0)
            return Result<IPipelineImplementationConfiguration>.Succeeded(pipeline);

        return await Pipelines.Get(pipeline.Id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
    }

    /// <summary>Streams every member of a domain, a page at a time.</summary>
    /// <typeparam name="T">The domain's implementation contract.</typeparam>
    /// <param name="read">Reads the page at a skip and take.</param>
    /// <param name="state">Receives the failure when a page cannot be read or a member cannot be composed.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <remarks>A failure ends the stream and is recorded on <paramref name="state"/>: what was sent before it stands, and the response says it ended early.</remarks>
    public static async IAsyncEnumerable<T> Pages<T>(
        Func<int, int, CancellationToken, Task<Result<ConfigurationPage<T>>>> read,
        MapState state,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var skip = 0;
        while (true)
        {
            var page = await read(skip, PageSize, ct).ConfigureAwait(false);
            if (!page.HasSucceeded(out var pageValue))
            {
                state.Fail(page.PassUp());
                yield break;
            }

            await foreach (var member in pageValue!.Items.WithCancellation(ct).ConfigureAwait(false))
                yield return member;

            if (!pageValue.Outcome.IsSuccess)
            {
                state.Fail(pageValue.Outcome);
                yield break;
            }

            if (!pageValue.HasMore) yield break;
            skip += PageSize;
        }
    }
}
