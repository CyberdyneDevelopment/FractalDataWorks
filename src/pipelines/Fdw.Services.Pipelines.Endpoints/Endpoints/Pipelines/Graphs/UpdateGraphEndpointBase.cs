using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Transformations.Configuration;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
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
        _chains = new StageChainLookup(transformations, logger.ForOwner<StageChainLookup>());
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<GraphPayload?>> FindForUpdate(GraphPayload request, CancellationToken ct) =>
        GraphRead.Find(_provider, request.Name, Logger, ct);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<GraphPayload>> Update(GraphPayload request, GraphPayload existing, CancellationToken ct)
    {
        // A failed read is passed up with its own code; only a pipeline that is not there answers ConfigurationNotFound (FDW-8952).
        var original = (await _provider.Get(request.Name, ct).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(ServicesResultCodes.ByName("ConfigurationNotFound"), Logger));
        if (!original.HasSucceeded(out var originalValue))
        {
            return original.PassUp<GraphPayload>();
        }

        var stored = originalValue!;

        // A pipeline's type does not change in an update: the request leaves it out (the stored one is kept) or states the stored one (FDW-6718).
        var type = GraphUpdateType.Choose(request.Implementation, stored.Implementation, Logger);
        if (!type.HasSucceeded(out var typeValue) || typeValue is null)
        {
            return type.PassUp<GraphPayload>();
        }

        request.Implementation = typeValue;
        var graph = GraphPayloadReader.Read(request, stored.Id, await GraphChainLookup.Resolve(_chains, request, ct).ConfigureAwait(false), Logger);
        if (!graph.HasSucceeded(out var graphValue) || graphValue is null)
        {
            return graph.PassUp<GraphPayload>();
        }

        var limits = await GraphRunLimitJudgment.Judge(graphValue, Resolve<IEffectiveSettingsProvider>(), RunTenant.Of(new ClaimsPrincipalAuthenticationContext(User)), Logger, ct).ConfigureAwait(false);
        if (!limits.IsSuccess)
        {
            return limits.PassUp<GraphPayload>();
        }

        // Why the stored organization is carried over (FDW-4362): the payload never states which organization owns the pipeline (a caller cannot assign one), and the graph is
        // rebuilt from the payload alone, so without this every save through the API cleared the owner that the run events and the organization's map are keyed on.
        graphValue.OrganizationId = stored.OrganizationId;

        // Why: a graph write states no component id, so a component that stays takes the stored one by its name, and what refers to it stays on it (FDW-8120).
        GraphComponentIdentity.Keep(stored, graphValue);

        // An update cannot move a pipeline to another organization (FDW-4573): naming the one it already belongs to, or none, is fine.
        var unchanged = PipelineOwner.OrganizationUnchanged(Logger, request.Name, stored.OrganizationId, request.OrgId);
        if (!unchanged.IsSuccess)
        {
            return unchanged.PassUp<GraphPayload>();
        }

        return await GraphSave.Update(_provider, graphValue, _dataSets, Resolve<IDataStoreConfigurationProvider>(), GraphScriptPermission.For(HttpContext), GraphHostStorePermission.For(HttpContext), Logger, ct).ConfigureAwait(false);
    }
}
