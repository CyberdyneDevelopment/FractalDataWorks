using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Transformations.Configuration;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Etl;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Services.Data;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Pipelines.Runs;
using Fdw.Services.Settings;
using Fdw.Services.Configuration;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Makes a pipeline from a template (FDW-3379): the template, the new pipeline's name and the values for the template's parameters.
/// </summary>
/// <remarks>
/// The new pipeline is an ordinary, separate pipeline. It is made by <see cref="TemplateFill"/> and then read, judged and saved exactly as a graph typed in the builder is,
/// so every rule of a save holds for it, including the permission to write scripts when the template holds one.
/// </remarks>
public abstract class CreateGraphFromTemplateEndpointBase : CrudCreateEndpointBase<GraphFromTemplatePayload, GraphPayload>
{
    private readonly IPipelineConfigurationProvider _provider;
    private readonly StageChainLookup _chains;
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly PipelineOwner _owner;

    /// <summary>Initializes a new instance of the <see cref="CreateGraphFromTemplateEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The pipeline domain's configuration provider.</param>
    /// <param name="transformations">Resolves the named transformations a field mapping's chain applies.</param>
    /// <param name="dataSets">The data sets, read for the type of the columns a destination's value sources fill.</param>
    /// <param name="owner">Decides the organization the new pipeline belongs to (FDW-4573).</param>
    protected CreateGraphFromTemplateEndpointBase(
        ILogger<CreateGraphFromTemplateEndpointBase> logger, IPipelineConfigurationProvider provider, ITransformationConfigurationProvider transformations,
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
    protected override string Route => "/pipelines/from-template";

    /// <inheritdoc />
    protected override string EndpointSummary => "Make a pipeline from a template";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Makes a new pipeline from a template: each parameter given a value is filled in wherever its {{Name}} appears and is no longer a parameter; the others stay run parameters. The new pipeline is separate from the template and records which template and version it came from.";

    /// <inheritdoc />
    protected override string GetResourceName(GraphFromTemplatePayload request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<bool>> CheckExists(GraphFromTemplatePayload request, CancellationToken ct) =>
        PipelineDraft.NameTaken(_provider, request.Name, ct);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<GraphPayload>> Create(GraphFromTemplatePayload request, CancellationToken ct)
    {
        var read = await _provider.Get(request.Template, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            return read.PassUp<GraphPayload>();
        }

        if (readValue is not GraphPipelineConfiguration { IsTemplate: true } template)
        {
            return GraphRefusal.Of<GraphPayload>($"'{request.Template}' is not a template: it does not exist, is not a graph pipeline, or is not marked as a template", Logger);
        }

        // The type is the type the template was saved as, read from the stored row: the request takes none of its own, and one it states that differs is refused (FDW-6718).
        var type = GraphTemplateType.Of(template, request.Implementation, Logger);
        if (!type.HasSucceeded(out var typeValue) || typeValue is null)
        {
            return type.PassUp<GraphPayload>();
        }

        var filled = TemplateFill.Apply(
            GraphPayloadWriter.Write(template), template.ModifyDate, request.Name, [.. request.Values.Select(value => new KeyValuePair<string, string>(value.Name, value.Value))], Logger);
        if (!filled.HasSucceeded(out var filledValue) || filledValue is null)
        {
            return filled;
        }

        filledValue.Implementation = typeValue;
        var graph = GraphPayloadReader.Read(filledValue, Guid.CreateVersion7(), await GraphChainLookup.Resolve(_chains, filledValue, ct).ConfigureAwait(false), Logger);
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
