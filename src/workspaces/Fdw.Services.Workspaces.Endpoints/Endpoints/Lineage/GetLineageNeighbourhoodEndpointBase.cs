using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Answers what feeds a node and what it feeds, out to a depth, with the pipeline on every edge that passes through one.</summary>
public abstract class GetLineageNeighbourhoodEndpointBase : LineageEndpointBase<LineageNeighbourhoodRequest, LineageNeighbourhoodResponse>
{
    /// <summary>Initializes a new instance of the <see cref="GetLineageNeighbourhoodEndpointBase"/> class.</summary>
    protected GetLineageNeighbourhoodEndpointBase(
        ILogger<GetLineageNeighbourhoodEndpointBase> logger,
        IDataSetConfigurationProvider dataSets,
        IDataStoreConfigurationProvider dataStores,
        PipelineServiceConfigurationProvider pipelines,
        IDataSetVariationConfigurationProvider variations,
        ICategoryConfigurationProvider categories,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IFrameworkAuthorizationService authorization)
        : base(logger, dataSets, dataStores, pipelines, variations, categories, workspaces, access, authorization)
    {
    }

    public override void Configure() => ConfigureLineage(
        "/lineage/neighbourhood",
        "Get the lineage neighbourhood of a node",
        "Walks from one data set, data store or pipeline toward what feeds it (up), what it feeds (down) or both, to a depth of 1 to 5, " +
        "and returns only that neighbourhood, never the whole graph. A step through a pipeline joins the data set the pipeline reads to the " +
        "one it writes and names the pipeline in its via; a pipeline that reads several inputs and writes several outputs gives a step for " +
        "each pair. The answer holds at most the configured number of nodes (Workspaces:Default:LineageMaxNodes, 500 by default) and says when it was cut short. Data stores are left out unless kinds names DataStore. " +
        "Connection is named by the console but not offered yet, and is reported in unavailableKinds. Hidden objects are absent, as on the map.");

    public override async Task HandleAsync(LineageNeighbourhoodRequest req, CancellationToken ct)
        => await Reply(await Walk(req, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<LineageNeighbourhoodResponse>> Walk(LineageNeighbourhoodRequest request, CancellationToken ct)
    {
        var limits = Resolve<WorkspaceLimits>();
        var query = LineageRequests.Neighbourhood(request, limits, LineageLogger);
        if (!query.HasSucceeded(out var queryValue)) return query.PassUp<LineageNeighbourhoodResponse>();

        var graph = await Reader.Read(request.Workspace, User, readCategories: false, ct).ConfigureAwait(false);
        if (!graph.HasSucceeded(out var graphValue)) return graph.PassUp<LineageNeighbourhoodResponse>();

        var focus = graphValue!.Node(queryValue!.Node);
        return focus is null
            ? MapRequestRefusals.NodeNotFound<LineageNeighbourhoodResponse>(LineageLogger, queryValue!.Node)
            : Answer(graphValue!, focus, queryValue!, limits.LineageMaxNodes);
    }

    [ReturnsResultCodes]
    private Result<LineageNeighbourhoodResponse> Answer(LineageGraph graph, LineageNode focus, LineageNeighbourhoodQuery query, int maxNodes)
    {
        var walk = graph.Neighbourhood(focus.Id, query.Direction, query.Depth, query.Kinds, maxNodes);
        var vias = LineageResponses.Vias(graph, walk.Flows, query.Kinds.Pipelines);

        WorkspaceLineageLog<LineageEndpointBase<LineageNeighbourhoodRequest, LineageNeighbourhoodResponse>>.NeighbourhoodWalked(
            LineageLogger, focus.Id, query.Direction.Wire, query.Depth, walk.Nodes.Count, walk.Flows.Count, walk.Truncated);
        return Result<LineageNeighbourhoodResponse>.Succeeded(LineageResponses.Neighbourhood(focus, walk, query.Kinds, vias, maxNodes));
    }
}
