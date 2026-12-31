using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.MessageLogging;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>
/// Streams the map: data stores, pipelines and data sets, how they relate, and the variations of each data set as tokens
/// on it, for everything the caller can see, one organization, or one workspace.
/// </summary>
/// <remarks>
/// <para>
/// This is the lineage graph and the workspace map as one map (FDW-1029). Nothing is composed whole: every member is read
/// through its domain as the caller, a page at a time, and sent before the next is composed. There is no layer of
/// connections or sources; a data store stands for them.
/// </para>
/// <para>
/// A node is drawn once, under an id built from its kind and logical id. Exploding a node (<see cref="GetMapChildrenEndpointBase"/>)
/// adds only that node's children, and the client merges by id.
/// </para>
/// </remarks>
public abstract class GetMapEndpointBase : MapEndpointBase<MapRequest>
{
    private readonly MapSources _sources;
    private readonly MapScopeSelector _scopes;
    private readonly IFrameworkAuthorizationService _authorization;
    private readonly IExecutionTracker _runs;
    private readonly IPipelineProjectMemberships _projects;

    /// <summary>Initializes a new instance of the <see cref="GetMapEndpointBase"/> class.</summary>
    protected GetMapEndpointBase(
        ILogger<GetMapEndpointBase> logger,
        IDataSetConfigurationProvider dataSets,
        IDataStoreConfigurationProvider dataStores,
        PipelineServiceConfigurationProvider pipelines,
        IDataSetVariationConfigurationProvider variations,
        ICategoryConfigurationProvider categories,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IFrameworkAuthorizationService authorization,
        IExecutionTracker runs,
        IPipelineProjectMemberships projects)
        : base(logger)
    {
        _runs = runs;
        _projects = projects;
        _sources = new MapSources(dataSets, dataStores, pipelines, pipelines, variations, categories);
        _scopes = new MapScopeSelector(workspaces, access, MapLogger.ForOwner<MapScopeSelector>());
        _authorization = authorization;
    }

    /// <inheritdoc />
    public override void Configure() => ConfigureMap(
        "/map",
        "Get the map",
        "Streams data stores, pipelines and data sets as nodes, and how they relate as edges, for everything the caller can see, " +
        "one organization (workspace and organization are exclusive query parameters) or one workspace. Each object appears once; " +
        "a data set carries its variations as per-kind counts. Nodes are sent as they are read; the counts and any error come last. " +
        "With Accept: application/x-ndjson the answer is one JSON object per line instead: scope first, then node lines (with progress lines), " +
        "then edge lines, then end last, which carries the counts, any error and, when maxNodes was reached, truncated with the cap. A " +
        "stream with no end line is incomplete.");

    /// <inheritdoc />
    public override Task HandleAsync(MapRequest req, CancellationToken ct) => SendStream(token => Open(req, token), ct, req.MaxNodes);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<MapStream>> Open(MapRequest request, CancellationToken ct)
    {
        if (request.MaxNodes is < 1)
            return Invalid<MapStream>($"maxNodes {request.MaxNodes} is below 1");

        var selection = await _scopes.Select(request.Workspace, request.Organization, ct).ConfigureAwait(false);
        if (!selection.HasSucceeded(out var selectionValue)) return selection.PassUp<MapStream>();

        var editing = await MapEditing.Resolve(
            _authorization, new ClaimsPrincipalAuthenticationContext(User), selectionValue!.CanEditScope, ct).ConfigureAwait(false);
        if (!editing.HasSucceeded(out var editingValue)) return editing.PassUp<MapStream>();

        // The workspace of each data set, read once for the whole map so each data set node names its own without a read of its own (FDW-4345).
        var workspaces = await _scopes.DataSetWorkspaces(ct).ConfigureAwait(false);
        return !workspaces.HasSucceeded(out var workspacesValue)
            ? workspaces.PassUp<MapStream>()
            : Result<MapStream>.Succeeded(new OverviewMapStream(selectionValue!, _sources.KeptBy(Resolve<IConfigurationGatewayProvider>()), editingValue!, MapLogger.ForOwner<OverviewMapStream>(), dataSetWorkspaces: workspacesValue, runs: _runs, projects: _projects));
    }
}
