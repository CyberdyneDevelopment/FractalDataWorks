using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Transformations.Configuration;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Data;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Pipelines.Runs;
using Fdw.Services.Settings;
using Fdw.Services.Configuration;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Creates a graph pipeline (FDW-1396): components wired by named nodes, saved as stated or refused whole.
/// </summary>
/// <remarks>
/// The graph is judged before anything is written: every component's settings against its kind and the shape of the whole graph
/// by the engine's own check. What only the data can say (that a data set exists) is checked when the pipeline runs.
/// </remarks>
public abstract class CreateGraphEndpointBase : CrudCreateEndpointBase<GraphPayload, GraphPayload>
{
    private readonly IPipelineConfigurationProvider _provider;
    private readonly StageChainLookup _chains;
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly PipelineOwner _owner;

    /// <summary>Initializes a new instance of the <see cref="CreateGraphEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The pipeline domain's configuration provider.</param>
    /// <param name="transformations">Resolves the named transformations a field mapping's chain applies.</param>
    /// <param name="dataSets">The data sets, read for the type of the columns a destination's value sources fill.</param>
    /// <param name="owner">Decides the organization the new pipeline belongs to (FDW-4573).</param>
    protected CreateGraphEndpointBase(
        ILogger<CreateGraphEndpointBase> logger, IPipelineConfigurationProvider provider, ITransformationConfigurationProvider transformations,
        IDataSetConfigurationProvider dataSets, PipelineOwner owner) : base(logger)
    {
        _owner = owner;
        _provider = provider;
        _chains = new StageChainLookup(transformations, logger.ForOwner<StageChainLookup>());
        _dataSets = dataSets;
    }

    /// <inheritdoc />
    protected override string ResourceName => "pipelines";

    /// <inheritdoc />
    protected override string Route => "/pipelines/graph";

    /// <inheritdoc />
    protected override string EndpointSummary => "Create a graph pipeline";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Creates a pipeline of components wired by named input and output nodes. The graph is refused whole, naming the component and the setting, when it cannot run.";

    /// <inheritdoc />
    protected override string GetResourceName(GraphPayload request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<bool>> CheckExists(GraphPayload request, CancellationToken ct) =>
        PipelineDraft.NameTaken(_provider, request.Name, ct);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<GraphPayload>> Create(GraphPayload request, CancellationToken ct)
    {
        var graph = GraphPayloadReader.Read(request, Guid.CreateVersion7(), await GraphChainLookup.Resolve(_chains, request, ct).ConfigureAwait(false), Logger);
        if (!graph.HasSucceeded(out var graphValue) || graphValue is null)
        {
            return graph.PassUp<GraphPayload>();
        }

        var limits = await GraphRunLimitJudgment.Judge(graphValue, Resolve<IEffectiveSettingsProvider>(), RunTenant.Of(new ClaimsPrincipalAuthenticationContext(User)), Logger, ct).ConfigureAwait(false);
        if (!limits.IsSuccess)
        {
            return limits.PassUp<GraphPayload>();
        }

        // A workspace the request states owns the pipeline instead of the default one, in the unit that makes it; a data set the save writes is placed as before (FDW-9475).
        using var stated = StatedPlacement.State(request.OwningWorkspace, "Pipeline");
        return await GraphSave.Save(_provider, graphValue, _owner, request.OrgId, _dataSets, Resolve<IDataStoreConfigurationProvider>(), GraphScriptPermission.For(HttpContext), GraphHostStorePermission.For(HttpContext), Logger, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override Task SendCreatedResponse(GraphPayload detail, CancellationToken ct) => Send.ResponseAsync(detail, 201, ct);
}
