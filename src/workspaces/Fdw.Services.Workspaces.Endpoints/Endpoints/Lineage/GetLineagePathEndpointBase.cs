using System.Collections.Generic;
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

/// <summary>Answers how one data set or data store reaches another, following the way data flows.</summary>
public abstract class GetLineagePathEndpointBase : LineageEndpointBase<LineagePathRequest, LineagePathResponse>
{
    /// <summary>Initializes a new instance of the <see cref="GetLineagePathEndpointBase"/> class.</summary>
    protected GetLineagePathEndpointBase(
        ILogger<GetLineagePathEndpointBase> logger,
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
        "/lineage/path",
        "Get how one node reaches another",
        "Finds the fewest steps data takes from one data set or data store to another, within maxDepth steps (1 to 8, 8 when omitted). " +
        "found is false when there is none. Each node's depth is its step count from the start; a step through a pipeline names it in its via. " +
        "Hidden objects are absent, so a path through one is not found.");

    public override async Task HandleAsync(LineagePathRequest req, CancellationToken ct)
        => await Reply(await Trace(req, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<LineagePathResponse>> Trace(LineagePathRequest request, CancellationToken ct)
    {
        var query = LineageRequests.Path(request, Resolve<WorkspaceLimits>(), LineageLogger);
        if (!query.HasSucceeded(out var queryValue)) return query.PassUp<LineagePathResponse>();

        var graph = await Reader.Read(request.Workspace, User, readCategories: false, ct).ConfigureAwait(false);
        if (!graph.HasSucceeded(out var graphValue)) return graph.PassUp<LineagePathResponse>();

        var missing = Missing(graphValue!, queryValue!);
        return missing is not null
            ? MapRequestRefusals.NodeNotFound<LineagePathResponse>(LineageLogger, missing)
            : Answer(graphValue!, queryValue!);
    }

    private static string? Missing(LineageGraph graph, LineagePathQuery query)
    {
        if (graph.Node(query.From) is null) return query.From;
        return graph.Node(query.To) is null ? query.To : null;
    }

    [ReturnsResultCodes]
    private Result<LineagePathResponse> Answer(LineageGraph graph, LineagePathQuery query)
    {
        var walk = graph.Path(query.From, query.To, query.MaxDepth);
        var flows = new List<LineageFlow>();
        if (walk is not null) flows = walk.Flows;

        var vias = LineageResponses.Vias(graph, flows, true);

        WorkspaceLineageLog<LineageEndpointBase<LineagePathRequest, LineagePathResponse>>.PathSearched(LineageLogger, query.From, query.To, query.MaxDepth, walk is null ? "not found" : "found");
        return Result<LineagePathResponse>.Succeeded(LineageResponses.Path(walk, query.MaxDepth, vias));
    }
}
