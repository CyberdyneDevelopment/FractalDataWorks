using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Connections.Tests.Bindings;

/// <summary>
/// The health history of ConnectionHealthRecords.feature (FDW-9639): a health service registered as scoped, so one is made in each scope the Host-scoped
/// writer takes; every one keeps what it wrote, and the context it was written in, in the one history the test holds.
/// </summary>
internal sealed class RecordedHealthChecks(RecordedHealthChecks.History history, IAuthenticationContextAccessor accessor) : IConnectionHealthService
{
    /// <inheritdoc />
    public Task<IGenericResult> RecordHealthCheck(
        Guid connectionId, string connectionName, bool isHealthy, int? responseTimeMs, string? errorMessage, CancellationToken cancellationToken = default)
    {
        lock (history.Checks)
        {
            history.Checks.Add(new ConnectionHealthCheckRecord
            {
                ConnectionId = connectionId, ConnectionName = connectionName, IsHealthy = isHealthy, ResponseTimeMs = responseTimeMs, ErrorMessage = errorMessage,
            });
            history.WrittenAs.Add(accessor.Current);
        }

        return Task.FromResult<IGenericResult>(GenericResult.Success());
    }

    /// <inheritdoc />
    public Task<IGenericResult<IReadOnlyList<ConnectionHealthCheckRecord>>> GetHistory(Guid connectionId, int count = 20, CancellationToken cancellationToken = default)
    {
        lock (history.Checks)
        {
            return Task.FromResult<IGenericResult<IReadOnlyList<ConnectionHealthCheckRecord>>>(
                GenericResult<IReadOnlyList<ConnectionHealthCheckRecord>>.Success(history.Checks.FindAll(check => check.ConnectionId == connectionId)));
        }
    }

    /// <inheritdoc />
    public Task<IGenericResult<IReadOnlyList<ConnectionHealthCurrentRecord>>> GetAllCurrent(CancellationToken cancellationToken = default)
        => Task.FromResult<IGenericResult<IReadOnlyList<ConnectionHealthCurrentRecord>>>(GenericResult<IReadOnlyList<ConnectionHealthCurrentRecord>>.Success([]));

    /// <summary>What every health service of the test wrote, and the context each record was written in.</summary>
    internal sealed class History
    {
        /// <summary>Gets the records written.</summary>
        public List<ConnectionHealthCheckRecord> Checks { get; } = [];

        /// <summary>Gets the context each record was written in, in the same order.</summary>
        public List<IAuthenticationContext?> WrittenAs { get; } = [];
    }
}
