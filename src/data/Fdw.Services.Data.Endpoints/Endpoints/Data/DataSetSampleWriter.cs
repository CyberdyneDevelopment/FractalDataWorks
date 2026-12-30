using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Replaces one named sample's rows for a data set.</summary>
/// <remarks>
/// Retires whatever current sample shares this (DataSetId, Name) — DataSetSample
/// carries no unique index over that pair, so the "one current sample per name" guarantee is
/// enforced here rather than by the schema, the same explicit-retire shape
/// <see cref="DataSetFieldStandInWriter"/> uses for its own field-level guarantee. A fresh Id chain
/// is then minted for the sample and every row/value below it; the retired sample's own rows and
/// values stay attached to its now-non-current Id and are never queried again.
/// </remarks>
internal static class DataSetSampleWriter
{
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<DataSetSampleResponse>> Upsert(
        IDataGateway gateway, string dataStoreName, string pathName, DataSetConfigurationProvider dataSets,
        Guid dataSetImplementationId, IReadOnlyDictionary<string, Guid> fieldIdsByName,
        DataSetSampleRequest request, ILogger<UpsertDataSetSampleEndpointBase> logger, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var sampleTarget = new DataStoreTarget(dataStoreName, pathName, "DataSetSample");

        var retired = await RetireCurrent(gateway, sampleTarget, dataSetImplementationId, request.SampleName, now, ct).ConfigureAwait(false);
        if (!retired.HasSucceeded(out var retiredValue) || retiredValue is not { } previous) return retired.PassUp<DataSetSampleResponse>();

        var sample = new DataSetSampleConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = request.SampleName,
            DataSetId = dataSetImplementationId,
            Description = request.Description,
            IsDefault = request.IsDefault,
            CreateDate = now,
        };
        var sampleResult = await gateway.Execute<ConfigurationWriteResult>(
            new ConfigurationSaveCommand<DataSetSampleConfiguration>(sample, replacesCurrent: true), sampleTarget, ct).ConfigureAwait(false);
        if (!sampleResult.HasSucceeded(out _)) return sampleResult.PassUp<DataSetSampleResponse>();

        if (request.IsDefault)
        {
            var clearedOthers = await ClearOtherDefaults(gateway, sampleTarget, dataSetImplementationId, sample.Id, now, ct).ConfigureAwait(false);
            if (!clearedOthers.IsSuccess) return clearedOthers.PassUp<DataSetSampleResponse>();
        }

        var rows = new List<Dictionary<string, string?>>();
        var rowTarget = new DataStoreTarget(dataStoreName, pathName, "DataSetSampleRow");
        var valueTarget = new DataStoreTarget(dataStoreName, pathName, "DataSetSampleValue");

        for (var ordinal = 0; ordinal < request.Rows.Count; ordinal++)
        {
            var written = await WriteRow(gateway, rowTarget, valueTarget, sample.Id, ordinal, request.Rows[ordinal], fieldIdsByName, request.Name, logger, now, ct)
                .ConfigureAwait(false);
            if (!written.HasSucceeded(out var writtenValue)) return written.PassUp<DataSetSampleResponse>();
            rows.Add(writtenValue!);
        }

        // The sample's description is kept in the descriptions table (FDW-6208), not on the sample's row: it replaces the one of the sample this one replaced.
        var described = await dataSets.DescribeSample(
            dataSetImplementationId, request.Name, sample.Id, sample.Name, request.Description, previous.Id, ct).ConfigureAwait(false);
        if (!described.IsSuccess) return described.PassUp<DataSetSampleResponse>();

        return Result<DataSetSampleResponse>.Succeeded(new DataSetSampleResponse
        {
            Name = sample.Name,
            Description = sample.Description,
            IsDefault = sample.IsDefault,
            Rows = rows,
        });
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<Dictionary<string, string?>>> WriteRow(
        IDataGateway gateway, DataStoreTarget rowTarget, DataStoreTarget valueTarget,
        Guid dataSetSampleId, int ordinal, Dictionary<string, string?> cells,
        IReadOnlyDictionary<string, Guid> fieldIdsByName, string dataSetName, ILogger<UpsertDataSetSampleEndpointBase> logger, DateTimeOffset now, CancellationToken ct)
    {
        var row = new DataSetSampleRowConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = $"row-{ordinal}",
            DataSetSampleId = dataSetSampleId,
            Ordinal = ordinal,
            CreateDate = now,
        };
        var rowResult = await gateway.Execute<ConfigurationWriteResult>(
            new ConfigurationSaveCommand<DataSetSampleRowConfiguration>(row, replacesCurrent: true), rowTarget, ct).ConfigureAwait(false);
        if (!rowResult.HasSucceeded(out _)) return rowResult.PassUp<Dictionary<string, string?>>();

        var written = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (fieldName, value) in cells)
        {
            if (!fieldIdsByName.TryGetValue(fieldName, out var fieldId))
            {
                DataSetSampleEndpointLog<UpsertDataSetSampleEndpointBase>.SampleUnknownField(logger, dataSetName, fieldName);
                continue;
            }

            var valueRow = new DataSetSampleValueConfiguration
            {
                Id = Guid.CreateVersion7(),
                Name = $"{row.Name}:{fieldName}",
                DataSetSampleRowId = row.Id,
                DataSetFieldId = fieldId,
                Value = value,
                CreateDate = now,
            };
            var valueResult = await gateway.Execute<ConfigurationWriteResult>(
                new ConfigurationSaveCommand<DataSetSampleValueConfiguration>(valueRow, replacesCurrent: true), valueTarget, ct).ConfigureAwait(false);
            if (!valueResult.HasSucceeded(out _)) return valueResult.PassUp<Dictionary<string, string?>>();

            written[fieldName] = value;
        }

        return Result<Dictionary<string, string?>>.Succeeded(written);
    }

    // The sample this one replaces: the Id of the current sample of the same name, or none when it is new.
    private sealed record RetiredSample(Guid? Id);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<RetiredSample>> RetireCurrent(
        IDataGateway gateway, DataStoreTarget sampleTarget, Guid dataSetImplementationId, string sampleName, DateTimeOffset now, CancellationToken ct)
    {
        var existingCommand = new QueryCommand<DataSetSampleConfiguration>
        {
            Filter = new FilterExpression
            {
                Root = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        new FilterCondition { PropertyName = "DataSetId", Operator = FilterOperators.ByName("Equal"), Value = dataSetImplementationId },
                        new FilterCondition { PropertyName = "Name", Operator = FilterOperators.ByName("Equal"), Value = sampleName },
                        new FilterCondition { PropertyName = "IsCurrent", Operator = FilterOperators.ByName("Equal"), Value = true },
                        new FilterCondition { PropertyName = "IsDeleted", Operator = FilterOperators.ByName("Equal"), Value = false },
                    ]
                }
            }
        };

        var existing = await gateway.Execute<IEnumerable<DataSetSampleConfiguration>>(existingCommand, sampleTarget, ct).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue)) return existing.PassUp<RetiredSample>();

        var current = existingValue?.FirstOrDefault();
        if (current is null) return Result<RetiredSample>.Succeeded(new RetiredSample(null));

        current.IsCurrent = false;
        current.ModifyDate = now;

        // Only what this retire changes: the row was read with the fields a plain read returns, so writing it back whole would set any withheld field to
        // its default (FDW-8698).
        var updateCommand = new UpdateCommand<DataSetSampleConfiguration>(current)
        {
            Sets = [nameof(current.IsCurrent), nameof(current.ModifyDate)],
            SeeksRows = true,
            Filter = new FilterExpression
            {
                Root = new FilterCondition { PropertyName = "Id", Operator = FilterOperators.ByName("Equal"), Value = current.Id }
            }
        };

        var retired = await gateway.Execute<int>(updateCommand, sampleTarget, ct).ConfigureAwait(false);
        return !retired.HasSucceeded(out _) ? retired.PassUp<RetiredSample>() : Result<RetiredSample>.Succeeded(new RetiredSample(current.Id));
    }

    /// <summary>Clears IsDefault on every other current sample for this data set, so at most one
    /// current sample is ever the default — confirmed live by react-ui-design as a real gap
    /// (happy-path and HappyPath both came back IsDefault=true).</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> ClearOtherDefaults(
        IDataGateway gateway, DataStoreTarget sampleTarget, Guid dataSetImplementationId, Guid exceptSampleId, DateTimeOffset now, CancellationToken ct)
    {
        var othersCommand = new QueryCommand<DataSetSampleConfiguration>
        {
            Filter = new FilterExpression
            {
                Root = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        new FilterCondition { PropertyName = "DataSetId", Operator = FilterOperators.ByName("Equal"), Value = dataSetImplementationId },
                        new FilterCondition { PropertyName = "IsDefault", Operator = FilterOperators.ByName("Equal"), Value = true },
                        new FilterCondition { PropertyName = "IsCurrent", Operator = FilterOperators.ByName("Equal"), Value = true },
                        new FilterCondition { PropertyName = "IsDeleted", Operator = FilterOperators.ByName("Equal"), Value = false },
                    ]
                }
            }
        };

        var others = await gateway.Execute<IEnumerable<DataSetSampleConfiguration>>(othersCommand, sampleTarget, ct).ConfigureAwait(false);
        if (!others.HasSucceeded(out var othersValue) || othersValue is null) return others.PassUp();

        foreach (var other in othersValue)
        {
            if (other.Id == exceptSampleId) continue;

            other.IsDefault = false;
            other.ModifyDate = now;

            // Only what this changes, for the same reason as the retire above (FDW-8698).
            var updateCommand = new UpdateCommand<DataSetSampleConfiguration>(other)
            {
                Sets = [nameof(other.IsDefault), nameof(other.ModifyDate)],
                SeeksRows = true,
                Filter = new FilterExpression
                {
                    Root = new FilterCondition { PropertyName = "Id", Operator = FilterOperators.ByName("Equal"), Value = other.Id }
                }
            };

            var cleared = await gateway.Execute<int>(updateCommand, sampleTarget, ct).ConfigureAwait(false);
            if (!cleared.HasSucceeded(out _)) return cleared.PassUp();
        }

        return Result.Succeeded();
    }
}
