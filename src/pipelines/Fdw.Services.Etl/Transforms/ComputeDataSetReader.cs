using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Transforms;

/// <summary>
/// Reads every row of a data set for a table a Compute stage binds to it. The stage names a data set and nothing else: which store or
/// connection holds its rows is the data gateway's business.
/// </summary>
/// <remarks>
/// The rows are read through the gateway's stable read of a data set (FDW-4911): in keyset pages by the data set's key fields, or, for a
/// kind that builds its whole set in memory, once and unpaged under the gateway's configured row cap. A data set that can be read neither
/// way is refused. No row is repeated or skipped, and the page size is the gateway's configuration, not a number written here.
/// </remarks>
internal static class ComputeDataSetReader
{
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>>> ReadAll(
        object? gatewayObject,
        string stageName,
        string tableName,
        string dataSet,
        ILogger<ComputeTransformType> logger,
        CancellationToken cancellationToken)
    {
        if (gatewayObject is not IDataGateway gateway)
        {
            return Failure.From(ComputeSetLog<ComputeTransformType>.NoGateway(logger, stageName, dataSet));
        }

        var opened = await gateway.OpenRecordSource(new QueryCommand<Dictionary<string, object?>>(), new DataSetTarget(dataSet), cancellationToken).ConfigureAwait(false);
        if (!opened.HasSucceeded(out var openedValue) || openedValue is not { } source)
        {
            return Unreadable(opened.PassUp(), stageName, tableName, dataSet, logger);
        }

        await using (source.ConfigureAwait(false))
        {
            var rows = new List<IReadOnlyDictionary<string, object?>>();
            await foreach (var record in source.Read(cancellationToken).ConfigureAwait(false))
            {
                if (!record.HasSucceeded(out var recordValue))
                {
                    return Unreadable(record.PassUp(), stageName, tableName, dataSet, logger);
                }

                rows.Add(recordValue.ToDictionary());
            }

            return Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>>.Succeeded(rows);
        }
    }

    // Why a cancel passes up whole: a read the caller cancelled did not fail, and DataSetUnreadable would answer the cancel as a failure (FDW-6067;
    // FDW-7870, r332: opened and record reached it with a cancel). The test is for a cancel exactly: an open that succeeded with no source is
    // unreadable too (FDW-7926).
    [ReturnsResultCodes(70629, 91010)]
    [ReturnsCodesOfArgument(nameof(cause))]
    private static Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>> Unreadable(
        Result cause, string stageName, string tableName, string dataSet, ILogger<ComputeTransformType> logger) =>
        cause.IsCancelled
            ? cause.PassUp<IReadOnlyList<IReadOnlyDictionary<string, object?>>>()
            : Failure.From(ComputeSetLog<ComputeTransformType>.DataSetUnreadable(logger, stageName, dataSet, tableName, FlowFailures.ReasonOf(cause) ?? string.Empty));
}
