using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Data;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Pipelines.Runs;
using Fdw.Services.Settings;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Replaces a graph pipeline whole (FDW-1396): what the request states is the graph, and what it leaves out is gone.
/// </summary>
/// <remarks>
/// A graph is one unit, so there is no patch of one component: the console sends the graph it drew. The judging and the save are
/// the create's.
/// </remarks>
public abstract class UpdateGraphEndpointBase : CrudUpdateEndpointBase<GraphPayload, GraphPayload>
{
    private readonly IPipelineConfigurationProvider _provider;
    private readonly StageChainLookup _chains;
    private readonly IDataSetConfigurationProvider _dataSets;

    /// <summary>Initializes a new instance of the <see cref="UpdateGraphEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The pipeline domain's configuration provider.</param>
    /// <param name="transformations">Resolves the named transformations a field mapping's chain applies.</param>
    /// <param name="dataSets">The data sets, read for the type of the columns a destination's value sources fill.</param>
    protected UpdateGraphEndpointBase(
        ILogger<UpdateGraphEndpointBase> logger, IPipelineConfigurationProvider provider, ITransformationConfigurationProvider transformations,
        IDataSetConfigurationProvider dataSets) : base(logger)
    {
        _provider = provider;
        _chains = new StageChainLookup(transformations, logger);
        _dataSets = dataSets;
    }

    /// <inheritdoc />
    protected override string ResourceName => "pipelines";

    /// <inheritdoc />
    protected override string Route => "/pipelines/{Name}/graph";


    /// <inheritdoc />
    protected override string EndpointSummary => "Replace a graph pipeline";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Replaces the components, links and dropped outputs of a graph pipeline with the graph in the body. The graph is refused whole when it cannot run.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(GraphPayload request) => request.Name;

    /// <inheritdoc />
    protected override Task<IGenericResult<GraphPayload?>> FindForUpdate(GraphPayload request, CancellationToken ct) =>
        GraphRead.Find(_provider, request.Name, ct);

    /// <inheritdoc />
    protected override async Task<IGenericResult<GraphPayload>> Update(GraphPayload request, GraphPayload existing, CancellationToken ct)
    {
        var original = await _provider.Get(request.Name, ct).ConfigureAwait(false);
        if (original.IsFailure || original.Value is null)
        {
            return GenericResult<GraphPayload>.Failure(ServicesResultCodes.ByName("ConfigurationNotFound"));
        }

        // A pipeline's type does not change in an update: the request leaves it out (the stored one is kept) or states the stored one (FDW-6718).
        var type = GraphUpdateType.Choose(request.Implementation, original.Value.Implementation, Logger);
        if (type.IsFailure || type.Value is null)
        {
            return type.ToNewResult<GraphPayload>();
        }

        request.Implementation = type.Value;
        var graph = GraphPayloadReader.Read(request, original.Value.Id, await GraphChainLookup.Resolve(_chains, request, ct).ConfigureAwait(false));
        if (graph.IsFailure || graph.Value is null)
        {
            return graph.ToNewResult<GraphPayload>();
        }

        var limits = GraphRunLimitJudgment.Judge(graph.Value, Resolve<IEffectiveSettingsProvider>(), RunTenant.Of(new ClaimsPrincipalAuthenticationContext(User)), Logger);
        if (limits.IsFailure)
        {
            return limits.ToNewResult<GraphPayload>();
        }

        // Why the stored organization is carried over (FDW-4362): the payload never states which organization owns the pipeline (a caller cannot assign one), and the graph is
        // rebuilt from the payload alone, so without this every save through the API cleared the owner that the run events and the organization's map are keyed on.
        graph.Value.OrgId = original.Value.OrgId;

        // Why: a graph write states no component id, so a component that stays takes the stored one by its name, and what refers to it stays on it (FDW-8120).
        GraphComponentIdentity.Keep(original.Value, graph.Value);

        // An update cannot move a pipeline to another organization (FDW-4573): naming the one it already belongs to, or none, is fine.
        var unchanged = PipelineOwner.OrganizationUnchanged(Logger, request.Name, original.Value.OrgId, request.OrgId);
        if (unchanged.IsFailure)
        {
            return unchanged.ToNewResult<GraphPayload>();
        }

        return await GraphSave.Update(_provider, graph.Value, _dataSets, Resolve<IDataStoreConfigurationProvider>(), GraphScriptPermission.For(HttpContext), Logger, ct).ConfigureAwait(false);
    }
}
