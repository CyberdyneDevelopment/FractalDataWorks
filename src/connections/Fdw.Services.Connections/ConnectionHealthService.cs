using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Logging;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using CmdBuilders = Fdw.Commands.Data.Extensions;

namespace Fdw.Services.Connections;

/// <summary>
/// Default implementation of <see cref="IConnectionHealthService"/> using <see cref="IDataGateway"/>
/// for persistence against <c>ops.ConnectionHealthCheck</c>.
/// </summary>
/// <remarks>
/// Why ConfigurationDb/conn, not OpsDb (FDW-623): health status is co-located with the connection domain
/// so the runtime never needs a second (OpsDb) connection just to record a probe — everything the
/// connection layer reads already comes from ConfigurationDb. The target table conn.ConnectionHealthCheck
/// is a plain, NON-versioned table, so writing a probe result is a single insert that never re-versions
/// the connection aggregate (the version-on-write churn this replaces).
/// </remarks>
public sealed class ConnectionHealthService : IConnectionHealthService
{
    private static string DataStoreName => PlatformConnection.Name;
    private const string PathName = "conn";
    private const string Container = "ConnectionHealthCheck";

    private readonly ILogger<ConnectionHealthService> _logger;
    private readonly IConfigurationGatewayProvider _configurationGateways;

    // The platform's own rows are read through the configuration gateway onto that store, never the request-facing
    // Main gateway (FDW-1068): Main runs whatever data store a request names, and these rows are not a request's to name.
    private IDataGateway Gateway
    {
        get
        {
            var found = _configurationGateways.Get(DataStoreName);
            return found.HasSucceeded(out var foundValue) && foundValue is { } gateway
                ? gateway
                : throw new InvalidOperationException(
                    $"No configuration gateway is available for connection '{DataStoreName}'. It must be declared in the host's configurationSchema.json. Reason: {found.NoValueReason().Message}",
                    new UnsuccessfulResultException(found.PassUp()));
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ConnectionHealthService"/> class.
    /// </summary>
    /// <param name="configurationGateways">The data gateway for health check history persistence.</param>
    /// <param name="logger">Optional logger; falls back to <see cref="NullLogger{T}"/>.</param>
    public ConnectionHealthService(IConfigurationGatewayProvider configurationGateways, ILogger<ConnectionHealthService>? logger = null)
    {
        _configurationGateways = configurationGateways;
        _logger = logger ?? NullLogger<ConnectionHealthService>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RecordHealthCheck(
        Guid connectionId,
        string connectionName,
        bool isHealthy,
        int? responseTimeMs,
        string? errorMessage,
        CancellationToken cancellationToken = default)
    {
        ConnectionHealthServiceLog<ConnectionHealthService>.RecordingHealthCheck(_logger, connectionName, connectionId, isHealthy);

        try
        {
            var insertRecord = new ConnectionHealthCheckInsertRecord
            {
                ConnectionId = connectionId,
                ConnectionName = connectionName,
                Status = isHealthy ? "Healthy" : "Unhealthy",
                IsHealthy = isHealthy,
                ResponseTimeMs = responseTimeMs,
                ErrorMessage = errorMessage
            };

            var command = CmdBuilders.Insert.Into<ConnectionHealthCheckInsertRecord>(Container)
                .DataStore(DataStoreName).Path(PathName)
                .Value(insertRecord);

            var insertResult = await Gateway.Execute<int>(command, cancellationToken).ConfigureAwait(false);

            if (!insertResult.IsSuccess)
            {
                ConnectionHealthServiceLog<ConnectionHealthService>.RecordHealthCheckCommandFailed(_logger, connectionName);
                return insertResult.PassUp();
            }

            if (isHealthy)
                ConnectionHealthServiceLog<ConnectionHealthService>.HealthCheckRecorded(_logger, connectionName, isHealthy, responseTimeMs);
            else
                ConnectionHealthServiceLog<ConnectionHealthService>.HealthCheckRecordedUnhealthy(_logger, connectionName, isHealthy, responseTimeMs);

            return Result.Succeeded();
        }
        catch (Exception ex)
        {
            return Failure.From(ConnectionHealthServiceLog<ConnectionHealthService>.RecordHealthCheckFailed(_logger, connectionName, ex.Message));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<ConnectionHealthCheckRecord>>> GetHistory(
        Guid connectionId,
        int count = 20,
        CancellationToken cancellationToken = default)
    {
        ConnectionHealthServiceLog<ConnectionHealthService>.QueryingHistory(_logger, connectionId, count);

        try
        {
            var command = Query.From<ConnectionHealthCheckRecord>(DataStoreName, PathName, Container)
                .Where(r => r.ConnectionId).Equal(connectionId)
                .Build();

            var result = await Gateway.Execute<IEnumerable<ConnectionHealthCheckRecord>>(command, cancellationToken)
                .ConfigureAwait(false);

            if (!result.HasSucceeded(out var resultValue) || resultValue is null)
            {
                ConnectionHealthServiceLog<ConnectionHealthService>.QueryHistoryCommandFailed(_logger, connectionId);
                return result.PassUp<IReadOnlyList<ConnectionHealthCheckRecord>>();
            }

            var history = resultValue
                .OrderByDescending(r => r.CheckedAt)
                .Take(count)
                .ToList();

            ConnectionHealthServiceLog<ConnectionHealthService>.HistoryRetrieved(_logger, connectionId, history.Count);
            return Result<IReadOnlyList<ConnectionHealthCheckRecord>>.Succeeded(history);
        }
        catch (Exception ex)
        {
            return Failure.From(ConnectionHealthServiceLog<ConnectionHealthService>.QueryHistoryFailed(_logger, connectionId, ex.Message));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<ConnectionHealthCurrentRecord>>> GetAllCurrent(
        CancellationToken cancellationToken = default)
    {
        ConnectionHealthServiceLog<ConnectionHealthService>.QueryingAllCurrent(_logger);

        try
        {
            var command = Query.From<ConnectionHealthCurrentRecord>(DataStoreName, PathName, "ConnectionHealthCurrent").Build();

            var result = await Gateway.Execute<IEnumerable<ConnectionHealthCurrentRecord>>(command, cancellationToken)
                .ConfigureAwait(false);

            if (!result.HasSucceeded(out var resultValue) || resultValue is null)
            {
                ConnectionHealthServiceLog<ConnectionHealthService>.QueryAllCurrentCommandFailed(_logger);
                return result.PassUp<IReadOnlyList<ConnectionHealthCurrentRecord>>();
            }

            var current = resultValue.ToList();
            ConnectionHealthServiceLog<ConnectionHealthService>.AllCurrentRetrieved(_logger, current.Count);
            return Result<IReadOnlyList<ConnectionHealthCurrentRecord>>.Succeeded(current);
        }
        catch (Exception ex)
        {
            return Failure.From(ConnectionHealthServiceLog<ConnectionHealthService>.QueryAllCurrentFailed(_logger, ex.Message));
        }
    }

    /// <summary>
    /// Internal record for inserting into ops.ConnectionHealthCheck. Excludes CheckedAt/CheckedBy so
    /// their DB defaults apply.
    /// </summary>
    private sealed class ConnectionHealthCheckInsertRecord
    {
        public Guid ConnectionId { get; set; }
        public string ConnectionName { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public bool IsHealthy { get; set; }
        public int? ResponseTimeMs { get; set; }
        public string? ErrorMessage { get; set; }
    }
}
