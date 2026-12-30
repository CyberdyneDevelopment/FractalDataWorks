using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Caching;

/// <summary>
/// ETag provider that computes ETags from the most recent RowId in a container.
/// Uses the DataGateway to query the latest RowId (ordered descending, take 1)
/// and hashes it to produce a stable, quoted ETag string.
/// </summary>
public sealed class RowIdETagProvider : IETagProvider
{
    private readonly IDataGatewayProvider _dataGateways;

    // Why resolved here rather than injected: the gateway is scoped and this is not, so holding one
    // would be a captive dependency. The provider is asked when a call is actually being made.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.Main);
    private readonly ILogger<RowIdETagProvider> _logger;

    /// <summary>
    /// Initializes a new instance of the <c>RowIdETagProvider</c> class.
    /// </summary>
    /// <param name="dataGateways">The data gateway for executing queries.</param>
    /// <param name="logger">Optional logger for trace-level diagnostics.</param>
    public RowIdETagProvider(IDataGatewayProvider dataGateways, ILogger<RowIdETagProvider>? logger)
    {
        _dataGateways = dataGateways;
        _logger = logger ?? NullLogger<RowIdETagProvider>.Instance;
    }

    /// <inheritdoc/>
    public async Task<string?> GetETag(string containerName, string connectionName, CancellationToken ct)
    {
        ETagLogger<RowIdETagProvider>.ETagQueryStarted(_logger, containerName, connectionName);

        try
        {
            var command = new QueryCommand<RowIdProjection>
            {
                Projection = new ProjectionExpression
                {
                    Fields = [new ProjectionField { PropertyName = "ModifyDate" }]
                },
                Ordering = new OrderingExpression
                {
                    OrderedFields =
                    [
                        new OrderedField
                        {
                            PropertyName = "ModifyDate",
                            Direction = SortDirections.ByName("Descending")
                        }
                    ]
                },
                Paging = new PagingExpression { Skip = 0, Take = 1 }
            };

            var result = await Gateway.Execute<System.Collections.Generic.IEnumerable<RowIdProjection>>(
                    command, new DataStoreTarget(connectionName, null, containerName), ct)
                .ConfigureAwait(false);

            if (!result.HasSucceeded(out var resultValue) || resultValue is null)
            {
                // Ended here (FDW-10710): an answer without an ETag is a whole answer, and the endpoint's own read reports a store that fails.
                result.PassUp().LogAndEnd(reason => ETagLogger<RowIdETagProvider>.ETagQueryFailed(_logger, containerName, connectionName, reason.Message));
                return null;
            }

            var latest = resultValue.FirstOrDefault();
            if (latest is null || latest.ModifyDate == default)
            {
                ETagLogger<RowIdETagProvider>.ETagNoRowId(_logger, containerName);
                return null;
            }

            var etag = ComputeETag(latest.ModifyDate);
            ETagLogger<RowIdETagProvider>.ETagComputed(_logger, containerName, etag);
            return etag;
        }
        catch (Exception ex)
        {
            ETagLogger<RowIdETagProvider>.ETagQueryError(_logger, ex, containerName, connectionName);
            return null;
        }
    }

    /// <summary>
    /// Computes a quoted ETag string from the latest ModifyDate using SHA256 truncation.
    /// </summary>
    private static string ComputeETag(DateTimeOffset modifyDate)
    {
        var bytes = BitConverter.GetBytes(modifyDate.UtcTicks);
        var hash = SHA256.HashData(bytes);
        var hex = Convert.ToHexString(hash, 0, 8);
        return string.Concat("\"", hex.ToLower(CultureInfo.InvariantCulture), "\"");
    }

    /// <summary>
    /// Internal projection type for reading only the latest ModifyDate from a container.
    /// </summary>
    internal sealed class RowIdProjection
    {
        /// <summary>Gets or sets the row's last-modified timestamp (the ETag change marker).</summary>
        public DateTimeOffset ModifyDate { get; set; }
    }
}
