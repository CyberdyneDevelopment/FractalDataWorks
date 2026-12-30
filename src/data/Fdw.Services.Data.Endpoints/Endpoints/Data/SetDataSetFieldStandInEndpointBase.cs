using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Sets a field's stand-in strategy — a named action on a field, not a CRUD resource, so
/// this is a raw POST-shaped (PATCH) endpoint rather than a <c>CrudUpdateEndpointBase</c> derivative.</summary>
/// <remarks>
/// Mints a fresh <c>DataSetFieldStandIn</c> row on every call; the unique index on
/// (DataSetFieldId WHERE IsCurrent) retires whatever strategy was set before, the same
/// version-on-write shape <see cref="DataSetFieldStandInWriter"/> documents.
/// </remarks>
public abstract class SetDataSetFieldStandInEndpointBase : Endpoint<SetDataSetFieldStandInRequest, DataSetFieldStandInResponse>
{
    private readonly DataSetConfigurationProvider _dataSets;
    private readonly IConfigurationGatewayProvider _configurationGateways;
    private readonly ILogger<SetDataSetFieldStandInEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="SetDataSetFieldStandInEndpointBase"/> class.</summary>
    protected SetDataSetFieldStandInEndpointBase(
        DataSetConfigurationProvider dataSets,
        IConfigurationGatewayProvider configurationGateways,
        ILogger<SetDataSetFieldStandInEndpointBase>? logger = null)
    {
        _dataSets = dataSets;
        _configurationGateways = configurationGateways;
        _logger = logger ?? NullLogger<SetDataSetFieldStandInEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Patch("/datasets/{Name}/fields/{Field}/standin");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("datasets:write");
#endif
        Summary(s =>
        {
            s.Summary = "Set a field's stand-in strategy";
            s.Description = "Sets or replaces which stand-in strategy a data set field uses to generate placeholder values.";
        });
        Tags("DataSets");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(SetDataSetFieldStandInRequest req, CancellationToken ct)
    {
        StandInEndpointLog<SetDataSetFieldStandInEndpointBase>.SettingStandIn(_logger, req.Name, req.Field, req.Strategy);

        if (ReferenceEquals(StandInStrategies.ByName(req.Strategy), StandInStrategies.NotFound))
        {
            await SendError(Failure.From(DataSetsResultCodes.ByName("StandInStrategyInvalid"), _logger, ResultDetails.Create("name", $"{req.Name}.{req.Field}", "strategy", req.Strategy)), ct).ConfigureAwait(false);
            return;
        }

        var validated = StandInParameterValidator.Validate(req.Name, req.Field, req.Strategy, req, _logger);
        if (!validated.IsSuccess) { await SendError(validated, ct).ConfigureAwait(false); return; }

        var resolved = await DataSetFieldResolver.Resolve(_dataSets, req.Name, req.Field, DataSetFieldAccess.AllowStandIns, _logger, ct).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue)) { await SendError(resolved.PassUp(), ct).ConfigureAwait(false); return; }
        if (resolvedValue is not { } found)
        {
            StandInEndpointLog<SetDataSetFieldStandInEndpointBase>.FieldNotFound(_logger, req.Name, req.Field);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(StandInEndpointLog<SetDataSetFieldStandInEndpointBase>.SetDataSetFieldStandInNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var gateway = _configurationGateways.Get(_dataSets.DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue)) { await SendError(gateway.PassUp(), ct).ConfigureAwait(false); return; }

        var written = await DataSetFieldStandInWriter.Write(
            gatewayValue!, _dataSets.DataStoreName, _dataSets.PathName, found.Field.Id, found.Field.Name, req, _logger, ct)
            .ConfigureAwait(false);
        if (!written.HasSucceeded(out var writtenValue))
        {
            StandInEndpointLog<SetDataSetFieldStandInEndpointBase>.StandInWriteFailed(_logger, req.Name, req.Field);
            await SendError(written.PassUp(), ct).ConfigureAwait(false);
            return;
        }

        StandInEndpointLog<SetDataSetFieldStandInEndpointBase>.StandInSet(_logger, req.Name, req.Field, req.Strategy);
        await Send.OkAsync(writtenValue!, ct).ConfigureAwait(false);
    }

    private async Task SendError(Result result, CancellationToken ct)
    {
        var (statusCode, errorResponse) = ResultHttpStatusMapper.Map(result, HttpContext);
        await Send.ResultAsync(TypedResults.Json(errorResponse, statusCode: statusCode)).WaitAsync(ct).ConfigureAwait(false);
    }
}
