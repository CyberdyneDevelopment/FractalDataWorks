using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// <c>DELETE /pipelines/{Name}/intended-flows/{FlowId}</c>: removes one thing an abstract pipeline said it would read or write (FDW-8724).
/// </summary>
/// <remarks>
/// The pipeline is saved whole by the judgment every graph save meets, so removing its last flow, which leaves it with no components and nothing planned, is
/// refused as an empty graph is: delete the pipeline instead.
/// </remarks>
public abstract class RemovePipelineIntendedFlowEndpointBase : CrudDeleteEndpointBase<RemovePipelineIntendedFlowRequest>
{
    private readonly IPipelineConfigurationProvider _provider;
    private readonly IDataSetConfigurationProvider _dataSets;

    /// <summary>Initializes a new instance of the <see cref="RemovePipelineIntendedFlowEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The pipeline domain's configuration provider.</param>
    /// <param name="dataSets">The data sets, which a graph save reads.</param>
    protected RemovePipelineIntendedFlowEndpointBase(ILogger<RemovePipelineIntendedFlowEndpointBase> logger, IPipelineConfigurationProvider provider, IDataSetConfigurationProvider dataSets)
        : base(logger)
    {
        _provider = provider;
        _dataSets = dataSets;
    }

    /// <inheritdoc />
    protected override string ResourceName => "pipelines";

    /// <inheritdoc />
    protected override string Route => "/pipelines/{Name}/intended-flows/{FlowId}";

    /// <inheritdoc />
    /// <remarks>Changing a pipeline's flows is a write of the pipeline, as the graph route's is, not a delete of it.</remarks>
    protected override string DeletePolicy => "pipelines:write";

    /// <inheritdoc />
    protected override string EndpointSummary => "Remove an intended flow of an abstract pipeline";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(RemovePipelineIntendedFlowRequest request) => $"{request.Name}/{request.FlowId}";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExistsForDelete(RemovePipelineIntendedFlowRequest request, CancellationToken ct)
    {
        var graph = await IntendedFlowEdits.Read(_provider, request.Name, Logger, ct).ConfigureAwait(false);
        if (!graph.HasSucceeded(out var graphValue) || graphValue is not { } read)
        {
            return graph.PassUp<bool>();
        }

        return Result<bool>.Succeeded(read.IntendedFlows.Any(flow => flow.Id == request.FlowId));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> Delete(RemovePipelineIntendedFlowRequest request, CancellationToken ct)
    {
        var graph = await IntendedFlowEdits.Read(_provider, request.Name, Logger, ct).ConfigureAwait(false);
        if (!graph.HasSucceeded(out var graphValue) || graphValue is not { } read)
        {
            return graph.PassUp();
        }

        read.IntendedFlows = [.. read.IntendedFlows.Where(flow => flow.Id != request.FlowId).Select((flow, position) =>
        {
            flow.Ordinal = position;
            return flow;
        })];

        var saved = await IntendedFlowEdits.Save(_provider, read, _dataSets, Resolve<IDataStoreConfigurationProvider>(), HttpContext, Logger, ct).ConfigureAwait(false);
        if (!saved.HasSucceeded(out _))
        {
            return saved.PassUp();
        }

        return Result.Succeeded();
    }
}
