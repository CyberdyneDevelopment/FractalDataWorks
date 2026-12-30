using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Lists a data set's hand-picked samples.</summary>
public abstract class ListDataSetSamplesEndpointBase : Endpoint<DataSetNameRequest, List<DataSetSampleResponse>>
{
    private readonly DataSetConfigurationProvider _dataSets;
    private readonly IConfigurationGatewayProvider _configurationGateways;
    private readonly ILogger<ListDataSetSamplesEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="ListDataSetSamplesEndpointBase"/> class.</summary>
    /// <remarks>
    /// The rows are configuration rows in the data set store the host declared, so they go through that store's
    /// configuration gateway: the main gateway refuses a request over a host-declared store.
    /// </remarks>
    protected ListDataSetSamplesEndpointBase(
        DataSetConfigurationProvider dataSets,
        IConfigurationGatewayProvider configurationGateways,
        ILogger<ListDataSetSamplesEndpointBase>? logger = null)
    {
        _dataSets = dataSets;
        _configurationGateways = configurationGateways;
        _logger = logger ?? NullLogger<ListDataSetSamplesEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/datasets/{Name}/samples");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("datasets:read");
#endif
        Summary(s =>
        {
            s.Summary = "List a data set's samples";
            s.Description = "Returns the data set's hand-picked sample sets, each with its own rows.";
        });
        Tags("DataSets");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(DataSetNameRequest req, CancellationToken ct)
    {
        DataSetSampleEndpointLog<ListDataSetSamplesEndpointBase>.ListingSamples(_logger, req.Name);

        var dataSet = await _dataSets.Get(req.Name, ct).ConfigureAwait(false);
        if (!dataSet.HasSucceeded(out var dataSetValue)) { await SendError(dataSet.PassUp(), ct).ConfigureAwait(false); return; }
        if (dataSetValue is null) { await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(DataSetSampleEndpointLog<ListDataSetSamplesEndpointBase>.ListDataSetSamplesNotFound(_logger)), HttpContext)).ConfigureAwait(false); return; }

        var allowed = DataSetFieldAccess.AllowStandIns(dataSetValue, _logger);
        if (!allowed.IsSuccess) { await SendError(allowed, ct).ConfigureAwait(false); return; }

        var fieldNamesById = dataSetValue.Fields.ToDictionary(f => f.Id, f => f.Name);

        var gateway = _configurationGateways.Get(_dataSets.DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue)) { await SendError(gateway.PassUp(), ct).ConfigureAwait(false); return; }

        // A sample's description is in the descriptions table, in the language of the caller's tenant (FDW-6208): one read for every sample of the data set.
        var descriptions = await _dataSets.SampleDescriptions(dataSetValue.Id, ct).ConfigureAwait(false);
        if (!descriptions.HasSucceeded(out var descriptionsValue) || descriptionsValue is not { } descriptionsById)
        {
            DataSetSampleEndpointLog<ListDataSetSamplesEndpointBase>.SamplesListFailed(_logger, req.Name);
            await SendError(descriptions.PassUp(), ct).ConfigureAwait(false);
            return;
        }

        var samples = await DataSetSampleReader.ListForDataSet(
            gatewayValue!, _dataSets.DataStoreName, _dataSets.PathName, dataSetValue.Id, fieldNamesById, descriptionsById, ct)
            .ConfigureAwait(false);
        if (!samples.HasSucceeded(out var samplesValue))
        {
            DataSetSampleEndpointLog<ListDataSetSamplesEndpointBase>.SamplesListFailed(_logger, req.Name);
            await SendError(samples.PassUp(), ct).ConfigureAwait(false);
            return;
        }

        DataSetSampleEndpointLog<ListDataSetSamplesEndpointBase>.SamplesListed(_logger, req.Name, samplesValue!.Count);
        await Send.OkAsync(samplesValue!, ct).ConfigureAwait(false);
    }

    private async Task SendError(Result result, CancellationToken ct)
    {
        var (statusCode, errorResponse) = ResultHttpStatusMapper.Map(result, HttpContext);
        await Send.ResultAsync(TypedResults.Json(errorResponse, statusCode: statusCode)).WaitAsync(ct).ConfigureAwait(false);
    }
}
