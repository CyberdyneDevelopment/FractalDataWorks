using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Etl;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>The map of a scope: its pipelines, data sets and data stores, and how they relate.</summary>
/// <remarks>
/// The nodes arrive as they are read, so a client can draw while the rest loads. The read order is fixed: the variations
/// first (one query), then pipelines, data sets and data stores, each member sent before the next is composed.
/// </remarks>
internal sealed class OverviewMapStream : MapStream
{
    private static readonly IReadOnlyDictionary<Guid, IReadOnlyList<WorkspaceMapVariationCountDto>> NoVariations =
        new Dictionary<Guid, IReadOnlyList<WorkspaceMapVariationCountDto>>();

    private readonly MapSelection _selection;
    private readonly MapSources _sources;
    private readonly bool _readVariations;
    private readonly bool _readCategories;
    private readonly IReadOnlyDictionary<Guid, MapWorkspaceRef>? _dataSetWorkspaces;
    private readonly IExecutionTracker? _runs;
    private readonly IPipelineProjectMemberships? _projects;
    private readonly ILogger<OverviewMapStream> _logger;

    /// <summary>Initializes the stream of a scope.</summary>
    /// <param name="selection">Which members the scope reads.</param>
    /// <param name="sources">The domain providers.</param>
    /// <param name="editing">What the caller may edit.</param>
    /// <param name="logger">The logger the stream reports through.</param>
    /// <param name="readVariations">
    /// Whether the data sets' variations are read and counted on their nodes. A caller that draws no variations (the lineage
    /// views) states <see langword="false"/> and does not pay for the read: the nodes then carry no variations, which means
    /// "not read", not "has none".
    /// </param>
    /// <param name="readCategories">
    /// Whether the DataSet category tree is read and each data set node names its category path. A caller that draws no category (the
    /// lineage views) states <see langword="false"/> and does not pay for the read, nor fail because of it: the nodes then carry no category.
    /// </param>
    /// <param name="dataSetWorkspaces">
    /// The workspace that owns each data set, by the data set's id, named on its node. A caller that draws no workspace (the lineage
    /// views) states none, and the nodes then carry no workspace.
    /// </param>
    /// <param name="runs">
    /// Where the latest run of each pipeline is read, once for the whole map, so each pipeline node names its latest run's state without a read of its own
    /// (FDW-4345). A caller that draws no runs (the lineage views) states none, and the nodes then carry no run state.
    /// </param>
    /// <param name="projects">
    /// Where the projects that run each pipeline are read, once for the whole map, so each pipeline node names its projects without a read of its own (FDW-4449). A caller that
    /// draws no projects (the lineage views) states none, and the nodes then carry no <c>projects</c>: "not read", not "in no project".
    /// </param>
    public OverviewMapStream(
        MapSelection selection,
        MapSources sources,
        MapEditing editing,
        ILogger<OverviewMapStream> logger,
        bool readVariations = true,
        bool readCategories = true,
        IReadOnlyDictionary<Guid, MapWorkspaceRef>? dataSetWorkspaces = null,
        IExecutionTracker? runs = null,
        IPipelineProjectMemberships? projects = null)
        : base(selection.Describe(), editing)
    {
        _runs = runs;
        _projects = projects;
        _dataSetWorkspaces = dataSetWorkspaces;
        _readCategories = readCategories;
        _selection = selection;
        _sources = sources;
        _readVariations = readVariations;
        _logger = logger;
    }

    /// <inheritdoc />
    public override async IAsyncEnumerable<MapNodeDto> Nodes([EnumeratorCancellation] CancellationToken ct = default)
    {
        WorkspaceMapLog<OverviewMapStream>.MapStarted(_logger, Scope.Kind);

        var variations = await ReadVariations(ct).ConfigureAwait(false);
        if (!variations.HasSucceeded(out var variationsValue))
        {
            State.Fail(variations.PassUp());
            yield break;
        }

        var counts = variationsValue!;

        var pipelines = await ReadPipelines(ct).ConfigureAwait(false);
        if (!pipelines.HasSucceeded(out var pipelinesValue))
        {
            State.Fail(pipelines.PassUp());
            yield break;
        }

        // The latest run of every pipeline of the map, read once, so no pipeline node costs a read of its own.
        var latest = await LatestRuns(pipelinesValue!, ct).ConfigureAwait(false);
        if (!latest.HasSucceeded(out var latestValue))
        {
            State.Fail(latest.PassUp());
            yield break;
        }

        // The projects that run each pipeline, read once, so no pipeline node costs a read of its own (FDW-4449).
        var projects = await ReadProjects(ct).ConfigureAwait(false);
        if (!projects.HasSucceeded(out var projectsValue))
        {
            State.Fail(projects.PassUp());
            yield break;
        }

        foreach (var node in PipelineNodes(pipelinesValue!, latestValue!, projectsValue))
            yield return node;

        // The DataSet category tree is read once for the whole map, so each data set node names its category path without a read of its own.
        var categories = await ReadCategories(ct).ConfigureAwait(false);
        if (!categories.HasSucceeded(out var categoriesValue))
        {
            State.Fail(categories.PassUp());
            yield break;
        }

        await foreach (var dataSet in _selection.DataSets(_sources, State, ct).WithCancellation(ct).ConfigureAwait(false))
        {
            // The node is built before the id is claimed: a data set that fails here is not left in the state as a node that was never sent.
            var node = DataSetNode(dataSet, counts, categoriesValue);
            if (!node.HasSucceeded(out var nodeValue))
            {
                State.Fail(node.PassUp());
                yield break;
            }

            if (!State.AddNode(MapNodeIds.DataSet(dataSet.Id))) continue;

            State.DataSetsByName[dataSet.Name] = dataSet.Id;
            State.DataSets.Add(LinksOf(dataSet));
            yield return Editing.Apply(_selection.Place(nodeValue!, dataSet.Id));
        }

        await foreach (var dataStore in _selection.DataStores(_sources, State, ct).WithCancellation(ct).ConfigureAwait(false))
        {
            if (!State.AddNode(MapNodeIds.DataStore(dataStore.Id))) continue;

            State.DataStoresByName[dataStore.Name] = dataStore.Id;
            if (dataStore.ConnectionId is { } connectionId)
                State.DataStoreConnections[dataStore.Name] = connectionId;

            yield return Editing.Apply(_selection.Place(MapNodes.DataStore(dataStore), dataStore.Id));
        }

        foreach (var other in _selection.UnreadNodes())
            if (State.AddNode(other.Id))
                yield return Editing.Apply(other);
    }

    /// <inheritdoc />
    public override IEnumerable<MapEdgeDto> Edges()
    {
        var drawn = MapEdges.ForDataSets(State).Concat(MapEdges.ForPipelines(State)).Concat(_selection.Declared());
        foreach (var edge in drawn)
            if (State.HasNode(edge.Source) && State.HasNode(edge.Target) && State.AddEdge(edge.Id))
                yield return Editing.Apply(edge);

        WorkspaceMapLog<OverviewMapStream>.MapStreamed(_logger, State.NodeCount, State.EdgeCount, State.Unresolved);
    }

    // The pipelines of the scope that were not sent before, each claimed as a node and read whole (their links are kept for the edges).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<IPipelineImplementationConfiguration>>> ReadPipelines(CancellationToken ct)
    {
        var pipelines = new List<IPipelineImplementationConfiguration>();
        await foreach (var pipeline in _selection.Pipelines(_sources, State, ct).WithCancellation(ct).ConfigureAwait(false))
        {
            if (!State.AddNode(MapNodeIds.Pipeline(pipeline.Id))) continue;

            // Why the pipeline is read whole here: a graph pipeline names its data sets in its steps, which the scope's record read leaves out.
            var whole = _selection.PipelinesAreWhole
                ? Result<IPipelineImplementationConfiguration>.Succeeded(pipeline)
                : await _sources.Whole(pipeline, ct).ConfigureAwait(false);
            if (!whole.HasSucceeded(out var wholeValue)) return whole.PassUp<List<IPipelineImplementationConfiguration>>();

            State.Pipelines.Add(LinksOf(wholeValue!));
            pipelines.Add(pipeline);
        }

        return Result<List<IPipelineImplementationConfiguration>>.Succeeded(pipelines);
    }

    // No tracker stated (the lineage views): no run is read, and no node names one.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyDictionary<string, IExecutionItem>>> LatestRuns(
        List<IPipelineImplementationConfiguration> pipelines, CancellationToken ct)
        => _runs is null || pipelines.Count == 0
            ? Result<IReadOnlyDictionary<string, IExecutionItem>>.Succeeded(new Dictionary<string, IExecutionItem>(StringComparer.OrdinalIgnoreCase))
            : await _runs.GetLatestRuns(pipelines.Select(p => p.Name).ToList(), ct).ConfigureAwait(false);

    // No reader stated (the lineage views): no project is read, and no node names one.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyDictionary<Guid, IReadOnlyList<string>>?>> ReadProjects(CancellationToken ct)
    {
        if (_projects is null)
            return Result<IReadOnlyDictionary<Guid, IReadOnlyList<string>>?>.NoValue();

        var read = await _projects.ByPipeline(ct).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue)
            ? read.PassUp<IReadOnlyDictionary<Guid, IReadOnlyList<string>>?>()
            : readValue is null ? Result<IReadOnlyDictionary<Guid, IReadOnlyList<string>>?>.NoValue() : Result<IReadOnlyDictionary<Guid, IReadOnlyList<string>>?>.Succeeded(readValue);
    }

    // Each pipeline's node, naming its latest run when it has one and its projects when the map reads them (none is an empty list).
    private IEnumerable<MapNodeDto> PipelineNodes(
        List<IPipelineImplementationConfiguration> pipelines, IReadOnlyDictionary<string, IExecutionItem> latest, IReadOnlyDictionary<Guid, IReadOnlyList<string>>? projects)
    {
        foreach (var pipeline in pipelines)
        {
            var run = latest.TryGetValue(pipeline.Name, out var found) ? found : null;
            var named = projects is null ? null : projects.TryGetValue(pipeline.Id, out var inProjects) ? inProjects : [];
            yield return Editing.Apply(_selection.Place(MapNodes.Pipeline(pipeline, run, named), pipeline.Id));
        }
    }

    // The variations of the data sets, or none when this stream is one that does not read them (the nodes then say "not read", not "has none").
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyDictionary<Guid, IReadOnlyList<WorkspaceMapVariationCountDto>>>> ReadVariations(CancellationToken ct)
        => _readVariations
            ? await _selection.VariationCounts(_sources, ct).ConfigureAwait(false)
            : Result<IReadOnlyDictionary<Guid, IReadOnlyList<WorkspaceMapVariationCountDto>>>.Succeeded(NoVariations);

    // The DataSet category tree, or nothing when this stream is one that does not read it (the lineage views draw no category): the nodes then
    // carry no category, which means "not read", not "sits under none".
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<CategoryTree?>> ReadCategories(CancellationToken ct)
    {
        if (!_readCategories)
            return Result<CategoryTree?>.NoValue();

        var tree = await _sources.DataSetCategories(_logger, ct).ConfigureAwait(false);
        return !tree.HasSucceeded(out var treeValue) ? tree.PassUp<CategoryTree?>() : treeValue is null ? Result<CategoryTree?>.NoValue() : Result<CategoryTree?>.Succeeded(treeValue);
    }

    // A data set that cites a category that is not in the tree is a fault in the store, and the label reports it as one.
    [ReturnsResultCodes(60002, 91010)]
    private Result<MapNodeDto> DataSetNode(
        IDataSetImplementationConfiguration dataSet,
        IReadOnlyDictionary<Guid, IReadOnlyList<WorkspaceMapVariationCountDto>> counts,
        CategoryTree? categories)
    {
        var workspace = _dataSetWorkspaces is not null && _dataSetWorkspaces.TryGetValue(dataSet.Id, out var held) ? held : null;
        if (categories is null)
            return Result<MapNodeDto>.Succeeded(MapNodes.DataSet(dataSet, VariationsOf(counts, dataSet.Id), null, workspace));

        var label = CategoryLinks.Label(categories, DataSetCategoryConfiguration.ImplementationName, dataSet.CategoryId, _logger);
        return !label.HasSucceeded(out var labelValue) || labelValue is null
            ? label.PassUp<MapNodeDto>()
            : Result<MapNodeDto>.Succeeded(MapNodes.DataSet(dataSet, VariationsOf(counts, dataSet.Id), labelValue.Path, workspace));
    }

    private static IReadOnlyList<WorkspaceMapVariationCountDto> VariationsOf(
        IReadOnlyDictionary<Guid, IReadOnlyList<WorkspaceMapVariationCountDto>> counts, Guid dataSetId)
        => counts.TryGetValue(dataSetId, out var found) ? found : [];

    private static MapPipelineLinks LinksOf(IPipelineImplementationConfiguration pipeline)
        => new(
        pipeline.Id, PipelineDataSets.Reads(pipeline), PipelineDataSets.Writes(pipeline), PipelineContainers.Reads(pipeline), PipelineContainers.Writes(pipeline))
        {
            Scripts = PipelineContainers.Scripts(pipeline),
        };

    // A variation reads the view it narrows, else the data set it varies (FDW-3638): that is its one source.
    private static IEnumerable<Guid> VariedFrom(IDataSetImplementationConfiguration dataSet)
    {
        if (dataSet is IDataSetVariationImplementationConfiguration variation)
            yield return variation.ParentVariationId is { } parent ? parent : variation.BaseDataSetId;
    }

    // A Graph data set has no source list (its Sources are empty by design): what it reads is what its components name, and what it only intends to read are
    // its intents (FDW-5296). Both come from the one reading of the graph, so the map, the lineage and the status agree.
    private static IReadOnlyList<GraphDataSetRead> GraphReads(IDataSetImplementationConfiguration dataSet)
        => dataSet is IGraphDataSetConfiguration graph ? GraphDataSetReads.Of(graph) : [];

    // The data store a read sits in: a data store is its own name, a container's is the store it is under.
    private static IEnumerable<string> GraphStores(IEnumerable<GraphDataSetRead> reads)
        => reads.Select(read => read.DataStoreName)
            .Where(name => !string.IsNullOrEmpty(name))
            .Select(name => name!);

    private static MapDataSetLinks LinksOf(IDataSetImplementationConfiguration dataSet)
    {
        var reads = GraphReads(dataSet);
        var graphReads = reads.Where(read => !read.IsIntended).ToList();
        var graphIntents = reads.Where(read => read.IsIntended).ToList();
        return new(
            dataSet.Id,
            dataSet.Sources
                .Select(source => source.DataStoreName)
                .Concat(GraphStores(graphReads))
                .Where(name => !string.IsNullOrEmpty(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(),
            dataSet.Sources
                .Where(source => source.SourceDataSetId.HasValue)
                .Select(source => source.SourceDataSetId!.Value)
                .Concat(VariedFrom(dataSet))
                .Distinct()
                .ToList(),
            dataSet.Sources
                .Select(source => source.SourceDataSetName)
                .Append(dataSet.SourceDataSetName)
                .Concat(graphReads.Where(read => string.Equals(read.Kind, GraphDataSetReadKinds.DataSet, StringComparison.Ordinal)).Select(read => read.Name))
                .Where(name => !string.IsNullOrEmpty(name))
                .Select(name => name!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList())
        {
            IsGraph = dataSet is IGraphDataSetConfiguration,
            IntendedDataStoreNames = GraphStores(graphIntents).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            IntendedFromIds = graphIntents.Where(read => read.DataSetId.HasValue).Select(read => read.DataSetId!.Value).Distinct().ToList(),
            IntendedFromNames = graphIntents
                .Where(read => string.Equals(read.Kind, GraphDataSetReadKinds.DataSet, StringComparison.Ordinal))
                .Select(read => read.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(),
        };
    }
}
