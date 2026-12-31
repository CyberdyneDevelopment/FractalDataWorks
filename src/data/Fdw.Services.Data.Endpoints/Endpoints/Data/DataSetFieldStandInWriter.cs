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
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Persists a field's stand-in: a fresh parent row, then the matching strategy's own child row.</summary>
/// <remarks>
/// Each set mints a brand new parent Id (not a new version of the prior one) since the strategy
/// itself, not just its parameters, can change. UX_DataSetFieldStandIn_Field_Current enforces one
/// current row per field, but ConfigurationSaveCommand's own version-on-write only retires by
/// matching <c>Id</c> — a fresh Id never matches, so the prior current row has to be retired
/// explicitly first (same shape as DetachWorkspaceRelationshipEndpointBase's retire), or the insert
/// below violates that index. Every child row always points at its own write's freshly-minted
/// parent Id, so no old child row is ever still reachable through the new parent — no explicit
/// child delete is needed.
/// </remarks>
internal static class DataSetFieldStandInWriter
{
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<DataSetFieldStandInResponse>> Write(
        IDataGateway gateway, string dataStoreName, string pathName,
        Guid dataSetFieldId, string fieldName, SetDataSetFieldStandInRequest request, ILogger logger, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var standInTarget = new DataStoreTarget(dataStoreName, pathName, "DataSetFieldStandIn");

        var retired = await RetireCurrent(gateway, standInTarget, dataSetFieldId, now, markDeleted: false, ct).ConfigureAwait(false);
        if (!retired.HasSucceeded(out _)) return retired.PassUp<DataSetFieldStandInResponse>();

        var standIn = new DataSetFieldStandInConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = $"{fieldName}:{request.Strategy}",
            DataSetFieldId = dataSetFieldId,
            NullPercent = request.NullPercent,
            Seed = request.Seed,
            CreateDate = now,
        };

        var standInResult = await gateway.Execute<ConfigurationWriteResult>(
            new ConfigurationSaveCommand<DataSetFieldStandInConfiguration>(standIn, replacesCurrent: true), standInTarget, ct).ConfigureAwait(false);
        if (!standInResult.HasSucceeded(out _)) return standInResult.PassUp<DataSetFieldStandInResponse>();

        var childResult = await WriteChild(gateway, dataStoreName, pathName, standIn, request, now, logger, ct).ConfigureAwait(false);
        if (!childResult.HasSucceeded(out var child)) return childResult.PassUp<DataSetFieldStandInResponse>();

        return Result<DataSetFieldStandInResponse>.Succeeded(new DataSetFieldStandInResponse
        {
            FieldId = dataSetFieldId,
            Field = fieldName,
            Strategy = request.Strategy,
            NullPercent = standIn.NullPercent,
            Seed = standIn.Seed,
            Parameters = child!,
        });
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<Dictionary<string, object?>>> WriteChild(
        IDataGateway gateway, string dataStoreName, string pathName,
        DataSetFieldStandInConfiguration standIn, SetDataSetFieldStandInRequest request, DateTimeOffset now, ILogger logger, CancellationToken ct)
    {
        var handler = StandInHandlers.For(request.Name, request.Field, request.Strategy, logger);
        return !handler.HasSucceeded(out var handlerValue)
            ? handler.PassUp<Dictionary<string, object?>>()
            : await handlerValue!.Write(gateway, dataStoreName, pathName, standIn, request, now, ct).ConfigureAwait(false);
    }

    /// <summary>Clears a field's stand-in: its current row is retired and marked deleted (FDW-982).</summary>
    /// <returns>True when a stand-in was cleared; false when the field had none.</returns>
    /// <remarks>
    /// A soft delete, like every other configuration delete. Every read starts from the current,
    /// undeleted parent row (<see cref="DataSetFieldStandInReader.FindActive"/>), so once that row is
    /// retired the field reads as having no stand-in, and its strategy row is unreachable, just as a
    /// replaced stand-in's is. The row stays as history.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<bool>> Clear(
        IDataGateway gateway, string dataStoreName, string pathName, Guid dataSetFieldId, CancellationToken ct)
        => RetireCurrent(gateway, new DataStoreTarget(dataStoreName, pathName, "DataSetFieldStandIn"), dataSetFieldId,
            DateTimeOffset.UtcNow, markDeleted: true, ct);

    // Retires the field's current stand-in row, if it has one. A replace retires it; a clear also marks
    // it deleted. The answer is whether there was a row to retire.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<bool>> RetireCurrent(
        IDataGateway gateway, DataStoreTarget standInTarget, Guid dataSetFieldId, DateTimeOffset now, bool markDeleted, CancellationToken ct)
    {
        var existingCommand = new QueryCommand<DataSetFieldStandInConfiguration>
        {
            Filter = new FilterExpression
            {
                Root = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        new FilterCondition { PropertyName = "DataSetFieldId", Operator = FilterOperators.ByName("Equal"), Value = dataSetFieldId },
                        new FilterCondition { PropertyName = "IsCurrent", Operator = FilterOperators.ByName("Equal"), Value = true },
                        new FilterCondition { PropertyName = "IsDeleted", Operator = FilterOperators.ByName("Equal"), Value = false },
                    ]
                }
            }
        };

        var existing = await gateway.Execute<IEnumerable<DataSetFieldStandInConfiguration>>(existingCommand, standInTarget, ct).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue)) return existing.PassUp<bool>();

        var current = existingValue?.FirstOrDefault();
        if (current is null) return Result<bool>.Succeeded(false);

        current.IsCurrent = false;
        current.IsDeleted = markDeleted;
        current.ModifyDate = now;

        // Only what this retire changes: the row was read with the fields a plain read returns, so writing it back whole would set any withheld field to
        // its default (FDW-8698).
        var updateCommand = new UpdateCommand<DataSetFieldStandInConfiguration>(current)
        {
            Sets = [nameof(current.IsCurrent), nameof(current.IsDeleted), nameof(current.ModifyDate)],
            SeeksRows = true,
            Filter = new FilterExpression
            {
                Root = new FilterCondition { PropertyName = "Id", Operator = FilterOperators.ByName("Equal"), Value = current.Id }
            }
        };

        var retired = await gateway.Execute<int>(updateCommand, standInTarget, ct).ConfigureAwait(false);
        return !retired.HasSucceeded(out _) ? retired.PassUp<bool>() : Result<bool>.Succeeded(true);
    }
}
