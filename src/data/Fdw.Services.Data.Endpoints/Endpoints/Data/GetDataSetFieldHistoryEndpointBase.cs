using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.DataSets;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Reads every stored version of a data set field (API-174).</summary>
/// <remarks>
/// Field configuration is versioned on write, so the history already exists as retired rows of
/// data.DataSetField under the field's logical Id; this reads them through
/// <see cref="ConfigurationVersions"/>. Each version lists the properties that differ from the one
/// before it, so a screen does not have to diff them itself.
/// </remarks>
public abstract class GetDataSetFieldHistoryEndpointBase : Endpoint<DataSetFieldRequest, DataSetFieldHistoryResponse>
{
    private const string FieldContainer = "DataSetField";

    private readonly DataSetConfigurationProvider _dataSets;
    private readonly IConfigurationGatewayProvider _configurationGateways;
    private readonly ILogger<GetDataSetFieldHistoryEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="GetDataSetFieldHistoryEndpointBase"/> class.</summary>
    /// <remarks>
    /// The rows are configuration rows in the data set store the host declared, so they go through that store's
    /// configuration gateway: the main gateway refuses a request over a host-declared store.
    /// </remarks>
    protected GetDataSetFieldHistoryEndpointBase(
        DataSetConfigurationProvider dataSets,
        IConfigurationGatewayProvider configurationGateways,
        ILogger<GetDataSetFieldHistoryEndpointBase>? logger = null)
    {
        _dataSets = dataSets;
        _configurationGateways = configurationGateways;
        _logger = logger ?? NullLogger<GetDataSetFieldHistoryEndpointBase>.Instance;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/datasets/{Name}/fields/{Field}/history");
#if DEVELOP
        AllowAnonymous();
#else
        Policies("datasets:read");
#endif
        Summary(s =>
        {
            s.Summary = "Get a data set field's history";
            s.Description = "Returns every stored version of the field, oldest first, each with the properties that changed from the version before it.";
        });
        Tags("DataSets");
    }

    /// <inheritdoc />
    public override async Task HandleAsync(DataSetFieldRequest req, CancellationToken ct)
    {
        DataSetFieldHistoryEndpointLog<GetDataSetFieldHistoryEndpointBase>.ReadingHistory(_logger, req.Name, req.Field);

        var resolved = await DataSetFieldResolver.Resolve(_dataSets, req.Name, req.Field, DataSetFieldAccess.AllowHistory, _logger, ct).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue)) { await SendError(resolved.PassUp(), ct).ConfigureAwait(false); return; }
        if (resolvedValue is not { } found)
        {
            DataSetFieldHistoryEndpointLog<GetDataSetFieldHistoryEndpointBase>.FieldNotFound(_logger, req.Name, req.Field);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(DataSetFieldHistoryEndpointLog<GetDataSetFieldHistoryEndpointBase>.GetDataSetFieldHistoryNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var gateway = _configurationGateways.Get(_dataSets.DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue)) { await SendError(gateway.PassUp(), ct).ConfigureAwait(false); return; }

        var versions = await ConfigurationVersions.Read<DataSetFieldConfiguration>(
            gatewayValue!,
            new DataStoreTarget(_dataSets.DataStoreName, _dataSets.PathName, FieldContainer),
            found.Field.Id,
            v => v.ModifyDate,
            ct).ConfigureAwait(false);
        if (!versions.HasSucceeded(out var versionsValue))
        {
            DataSetFieldHistoryEndpointLog<GetDataSetFieldHistoryEndpointBase>.HistoryReadFailed(_logger, req.Name, req.Field);
            await SendError(versions.PassUp(), ct).ConfigureAwait(false);
            return;
        }

        // The text of each version is not a column of the field's row any more (FDW-6208): it is read from the descriptions table, beside the versions of the field.
        var described = await _dataSets.FieldDescriptionVersions(found.Field.Id, ct).ConfigureAwait(false);
        if (!described.HasSucceeded(out var describedValue))
        {
            DataSetFieldHistoryEndpointLog<GetDataSetFieldHistoryEndpointBase>.HistoryReadFailed(_logger, req.Name, req.Field);
            await SendError(described.PassUp(), ct).ConfigureAwait(false);
            return;
        }

        var texts = DescriptionHistory.TextsOf([.. versionsValue!.Select(version => version.ModifyDate)], describedValue!);
        var dtos = new List<DataSetFieldVersionDto>(versionsValue!.Count);
        DataSetFieldConfiguration? previous = null;
        string? previousText = null;
        foreach (var version in versionsValue)
        {
            var text = texts[dtos.Count];
            dtos.Add(ToDto(dtos.Count + 1, version, previous, text, previousText));
            previous = version;
            previousText = text;
        }

        DataSetFieldHistoryEndpointLog<GetDataSetFieldHistoryEndpointBase>.HistoryRead(_logger, req.Name, req.Field, dtos.Count);
        await Send.OkAsync(
            new DataSetFieldHistoryResponse { FieldId = found.Field.Id, Field = found.Field.Name, DataSet = req.Name, Versions = dtos },
            ct).ConfigureAwait(false);
    }

    private static DataSetFieldVersionDto ToDto(int number, DataSetFieldConfiguration v, DataSetFieldConfiguration? previous, string description, string? previousDescription) => new()
    {
        Version = number,
        IsCurrent = v.IsCurrent,
        IsDeleted = v.IsDeleted,
        ChangedAt = v.ModifyDate,
        ChangedBy = v.ModifyBy,
        ChangedOnBehalfOf = v.ModifyOnBehalfOf,
        Changes = previous is null ? [] : Changed(previous, v, previousDescription, description),
        Name = v.Name,
        TypeName = v.TypeName,
        Description = description,
        Role = v.Role,
        IsKey = v.IsKey,
        IsNullable = v.IsNullable,
        IsRequired = v.IsRequired,
        IsIndexed = v.IsIndexed,
        MaxLength = v.MaxLength,
        DefaultValue = v.DefaultValue,
        Ordinal = v.Ordinal,
        CalculationName = v.CalculationName,
    };

    // The properties a person edits. Audit and key columns change on every version by definition,
    // so they would make every version look changed.
    private static List<string> Changed(DataSetFieldConfiguration a, DataSetFieldConfiguration b, string? descriptionBefore, string descriptionAfter)
    {
        var changes = new List<string>();
        if (!string.Equals(a.Name, b.Name, StringComparison.Ordinal)) changes.Add(nameof(b.Name));
        if (!string.Equals(a.TypeName, b.TypeName, StringComparison.Ordinal)) changes.Add(nameof(b.TypeName));
        if (!string.Equals(descriptionBefore, descriptionAfter, StringComparison.Ordinal)) changes.Add(nameof(b.Description));
        if (!string.Equals(a.Role, b.Role, StringComparison.Ordinal)) changes.Add(nameof(b.Role));
        if (a.IsKey != b.IsKey) changes.Add(nameof(b.IsKey));
        if (a.IsNullable != b.IsNullable) changes.Add(nameof(b.IsNullable));
        if (a.IsRequired != b.IsRequired) changes.Add(nameof(b.IsRequired));
        if (a.IsIndexed != b.IsIndexed) changes.Add(nameof(b.IsIndexed));
        if (a.MaxLength != b.MaxLength) changes.Add(nameof(b.MaxLength));
        if (!string.Equals(a.DefaultValue, b.DefaultValue, StringComparison.Ordinal)) changes.Add(nameof(b.DefaultValue));
        if (a.Ordinal != b.Ordinal) changes.Add(nameof(b.Ordinal));
        if (!string.Equals(a.CalculationName, b.CalculationName, StringComparison.Ordinal)) changes.Add(nameof(b.CalculationName));
        if (a.IsDeleted != b.IsDeleted) changes.Add(nameof(b.IsDeleted));
        return changes;
    }

    private async Task SendError(Result result, CancellationToken ct)
    {
        var (statusCode, errorResponse) = ResultHttpStatusMapper.Map(result, HttpContext);
        await Send.ResultAsync(TypedResults.Json(errorResponse, statusCode: statusCode)).WaitAsync(ct).ConfigureAwait(false);
    }
}
