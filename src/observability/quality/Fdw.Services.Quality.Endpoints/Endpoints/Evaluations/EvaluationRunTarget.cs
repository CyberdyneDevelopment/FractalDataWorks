using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Endpoints;

/// <summary>The data set a run reads.</summary>
public static class EvaluationRunTarget
{
    /// <summary>The read of a data set that its evaluations are checked against (FDW-9497).</summary>
    /// <param name="dataSetId">The data set's id.</param>
    /// <param name="dataSetName">The data set's name.</param>
    /// <param name="tenantId">The tenant the check runs for.</param>
    /// <param name="rows">The rows read.</param>
    /// <returns>The subject.</returns>
    public static DataSetRead Subject(Guid dataSetId, string dataSetName, Guid tenantId, IReadOnlyList<Dictionary<string, object>> rows) =>
        new(
            dataSetId,
            dataSetName,
            tenantId,
            DateTimeOffset.UtcNow,
            rows.Count,
            [.. rows.Select(row => (IReadOnlyDictionary<string, object?>)row.ToDictionary(pair => pair.Key, pair => (object?)pair.Value, row.Comparer))]);

    /// <summary>Reads the rows a run checks.</summary>
    /// <remarks>
    /// A read the gateway refuses or cannot make is returned as that failure (FDW-1162). Its code decides the status the
    /// caller is answered with and, for a refusal, the reason they are shown; a check never runs over no rows in its place,
    /// and never reports itself as a completed check that failed.
    /// </remarks>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="gateway">The gateway the data set is read through.</param>
    /// <param name="dataSetName">The data set whose rows are checked.</param>
    /// <param name="logger">The endpoint's logger.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The rows, or the gateway's own failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<Dictionary<string, object>>>> ReadRows<TOwner>(
        IDataGateway gateway, string dataSetName, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var read = await gateway.Execute<IEnumerable<Dictionary<string, object>>>(
            new QueryCommand<Dictionary<string, object>>(), new DataSetTarget(dataSetName), cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } rows)
        {
            QualityCheckEndpointLog<TOwner>.RowsNotRead(logger, dataSetName);
            return read.PassUp<IReadOnlyList<Dictionary<string, object>>>();
        }

        return Result<IReadOnlyList<Dictionary<string, object>>>.Succeeded(rows.ToList());
    }
}
