using System.Threading;
using Fdw.Web.RestEndpoints.ErrorMapping;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Web.RestEndpoints.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Results;
using Fdw.Services.Pipelines.Abstractions;

namespace Fdw.Operations.Endpoints;

/// <summary>
/// Reads the dataflow graph inputs once and answers with one layer of the graph. The route and the
/// permission belong to the endpoint that names them; the layer is the only thing that differs.
/// </summary>
public abstract class DataflowLayerEndpointBase : EndpointWithoutRequest<DataflowGraphResponse>
{
    private readonly DataflowGraphConfigurationProvider _provider;
    private readonly IPipelineConfigurationProvider _pipelineProvider;
    private readonly ILogger<DataflowLayerEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataflowLayerEndpointBase"/> class.</summary>
    private protected DataflowLayerEndpointBase(
        DataflowGraphConfigurationProvider provider,
        IPipelineConfigurationProvider pipelineProvider,
        ILogger<DataflowLayerEndpointBase> logger)
    {
        _provider = provider;
        _pipelineProvider = pipelineProvider;
        _logger = logger;
    }

    /// <summary>Gets whether the layer draws the category path of a data set, which makes the load read the category tree.</summary>
    private protected abstract bool NamesCategories { get; }

    /// <summary>Draws the layer this endpoint serves from the inputs.</summary>
    private protected abstract DataflowGraphResponse BuildLayer(DataflowGraphInputs inputs);

    /// <summary>Builds and returns the layer, rooted at one pipeline when <c>pipelineName</c> is given.</summary>
    public override async Task HandleAsync(CancellationToken ct)
    {
        EndpointLog<DataflowLayerEndpointBase>.ListingResources(_logger, "dataflow graph");

        var loaded = await DataflowGraphInputsLoader.Load(_provider, _pipelineProvider, _logger, NamesCategories, ct).ConfigureAwait(false);
        if (!loaded.HasSucceeded(out var loadedValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(loaded, HttpContext)).ConfigureAwait(false);
            return;
        }

        var inputs = loadedValue!;
        var pipelineFilter = Query<string>("pipelineName", isRequired: false);
        if (!string.IsNullOrWhiteSpace(pipelineFilter))
        {
            if (!inputs.HasPipeline(pipelineFilter))
            {
                await WritePipelineNotFound(pipelineFilter, ct).ConfigureAwait(false);
                return;
            }

            inputs = inputs.ForPipeline(pipelineFilter);
        }

        var response = BuildLayer(inputs);
        DataflowGraphConfigurationProviderLog<DataflowLayerEndpointBase>.Loaded(
            _logger, response.Stats.DataSetCount, response.Stats.DataStoreCount, response.Stats.SourceCount);
        await Send.OkAsync(response, ct).ConfigureAwait(false);
    }

    private async Task WritePipelineNotFound(string pipelineName, CancellationToken ct)
    {
        DataflowGraphConfigurationProviderLog<DataflowLayerEndpointBase>.PipelineNotFound(_logger, pipelineName);
        await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OperationsEndpointLog<DataflowLayerEndpointBase>.DataflowPipelineNotFound(_logger, pipelineName)), HttpContext)).WaitAsync(ct).ConfigureAwait(false);
    }
}
