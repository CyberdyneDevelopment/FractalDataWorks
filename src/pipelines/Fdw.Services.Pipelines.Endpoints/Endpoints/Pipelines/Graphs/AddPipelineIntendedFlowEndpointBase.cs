using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// <c>POST /pipelines/{Name}/intended-flows</c>: states one more thing an abstract pipeline will read or write (FDW-8724).
/// </summary>
/// <remarks>
/// The pipeline is saved whole by the judgment every graph save meets, so a flow beside components is refused, as is one that names what its kind does not take.
/// A flow already stated (the same direction and target) is a conflict. The answer is the pipeline as the graph route reads it.
/// </remarks>
public abstract class AddPipelineIntendedFlowEndpointBase : CrudCreateEndpointBase<AddPipelineIntendedFlowRequest, GraphPayload>
{
    private readonly IPipelineConfigurationProvider _provider;
    private readonly IDataSetConfigurationProvider _dataSets;

    /// <summary>Initializes a new instance of the <see cref="AddPipelineIntendedFlowEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The pipeline domain's configuration provider.</param>
    /// <param name="dataSets">The data sets, which a graph save reads.</param>
    protected AddPipelineIntendedFlowEndpointBase(ILogger<AddPipelineIntendedFlowEndpointBase> logger, IPipelineConfigurationProvider provider, IDataSetConfigurationProvider dataSets)
        : base(logger)
    {
        _provider = provider;
        _dataSets = dataSets;
    }

    /// <inheritdoc />
    protected override string ResourceName => "pipelines";

    /// <inheritdoc />
    protected override string Route => "/pipelines/{Name}/intended-flows";

    /// <inheritdoc />
    protected override string EndpointSummary => "State what an abstract pipeline will read or write";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Adds an intended flow to an abstract pipeline: a direction (Reads or Writes) and a target, a data set, a data store or a container, named by name. The target need not exist.";

    /// <inheritdoc />
    protected override string DuplicateMessage(AddPipelineIntendedFlowRequest request) => "The pipeline already states this intended flow";

    /// <inheritdoc />
    protected override string GetResourceName(AddPipelineIntendedFlowRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExists(AddPipelineIntendedFlowRequest request, CancellationToken ct)
    {
        var graph = await IntendedFlowEdits.Read(_provider, request.Name, Logger, ct).ConfigureAwait(false);
        if (!graph.HasSucceeded(out var graphValue) || graphValue is not { } read)
        {
            return graph.PassUp<bool>();
        }

        return Result<bool>.Succeeded(IntendedFlowEdits.States(read, GraphPayloadReader.IntendedFlow(request, read.IntendedFlows.Count)));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<GraphPayload>> Create(AddPipelineIntendedFlowRequest request, CancellationToken ct)
    {
        var graph = await IntendedFlowEdits.Read(_provider, request.Name, Logger, ct).ConfigureAwait(false);
        if (!graph.HasSucceeded(out var graphValue) || graphValue is not { } read)
        {
            return graph.PassUp<GraphPayload>();
        }

        read.IntendedFlows.Add(GraphPayloadReader.IntendedFlow(request, read.IntendedFlows.Count));
        return await IntendedFlowEdits.Save(_provider, read, _dataSets, Resolve<IDataStoreConfigurationProvider>(), HttpContext, Logger, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override Task SendCreatedResponse(GraphPayload detail, CancellationToken ct) => Send.ResponseAsync(detail, 201, ct);
}
