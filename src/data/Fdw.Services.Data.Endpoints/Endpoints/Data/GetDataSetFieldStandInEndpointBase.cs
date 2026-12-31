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

/// <summary>Reads a field's currently active stand-in, if any.</summary>
/// <remarks>
/// Dedicated read rather than folded into GetDataSetFieldsEndpointBase: the console cannot infer
/// "which strategy table has a row" from the field payload alone, so this is the one place that
/// says it, per react-ui-design's own console ask. A stand-in is a sub-resource with its own tables,
/// not a column of the field row like classification, datum type and filterable, so reading every
/// field's at once is <see cref="GetDataSetStandInsEndpointBase"/> (FDW-1063), over the same reader.
/// </remarks>
public abstract class GetDataSetFieldStandInEndpointBase : Endpoint<DataSetFieldRequest, DataSetFieldStandInResponse>
{
    private readonly DataSetConfigurationProvider _dataSets;
    private readonly IConfigurationGatewayProvider _configurationGateways;
    private readonly ILogger<GetDataSetFieldStandInEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="GetDataSetFieldStandInEndpointBase"/> class.</summary>
    protected GetDataSetFieldStandInEndpointBase(
        DataSetConfigurationProvider dataSets,
        IConfigurationGatewayProvider configurationGateways,
        ILogger<GetDataSetFieldStandInEndpointBase>? logger = null)
    {
        _dataSets = dataSets;
        _configurationGateways = configurationGateways;
        _logger = logger ?? NullLogger<GetDataSetFieldStandInEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/datasets/{Name}/fields/{Field}/standin");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("datasets:read");
#endif
        Summary(s =>
        {
            s.Summary = "Get a field's stand-in strategy";
            s.Description = "Returns the stand-in strategy currently active on a data set field, or 404 if none is set.";
        });
        Tags("DataSets");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(DataSetFieldRequest req, CancellationToken ct)
    {
        StandInEndpointLog<GetDataSetFieldStandInEndpointBase>.GettingStandIn(_logger, req.Name, req.Field);

        var resolved = await DataSetFieldResolver.Resolve(_dataSets, req.Name, req.Field, DataSetFieldAccess.AllowStandIns, _logger, ct).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue)) { await SendError(resolved.PassUp(), ct).ConfigureAwait(false); return; }
        if (resolvedValue is not { } found)
        {
            StandInEndpointLog<GetDataSetFieldStandInEndpointBase>.FieldNotFound(_logger, req.Name, req.Field);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(StandInEndpointLog<GetDataSetFieldStandInEndpointBase>.GetDataSetFieldStandInNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var gateway = _configurationGateways.Get(_dataSets.DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue)) { await SendError(gateway.PassUp(), ct).ConfigureAwait(false); return; }

        var active = await DataSetFieldStandInReader.FindActive(
            gatewayValue!, _dataSets.DataStoreName, _dataSets.PathName, found.Field.Id, found.Field.Name, _logger, ct)
            .ConfigureAwait(false);
        if (!active.HasSucceeded(out var activeValue))
        {
            StandInEndpointLog<GetDataSetFieldStandInEndpointBase>.StandInReadFailed(_logger, req.Name, req.Field);
            await SendError(active.PassUp(), ct).ConfigureAwait(false);
            return;
        }

        if (activeValue is null) { await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(StandInEndpointLog<GetDataSetFieldStandInEndpointBase>.GetDataSetFieldStandInNotFound2(_logger)), HttpContext)).ConfigureAwait(false); return; }

        await Send.OkAsync(activeValue, ct).ConfigureAwait(false);
    }

    private async Task SendError(Result result, CancellationToken ct)
    {
        var (statusCode, errorResponse) = ResultHttpStatusMapper.Map(result, HttpContext);
        await Send.ResultAsync(TypedResults.Json(errorResponse, statusCode: statusCode)).WaitAsync(ct).ConfigureAwait(false);
    }
}
