using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Connections;

/// <summary>
/// The inner writer of the connection health records (FDW-9639): writes one test's record through <see cref="IConnectionHealthService"/> in the DI scope the
/// Host-scoped writer opened for it, as the system acting in the tenant the test was made in, so the row is kept under that tenant as when the test wrote it.
/// </summary>
public sealed class ConnectionHealthRecords : IConnectionHealthRecords
{
    private readonly IConnectionHealthService _health;
    private readonly IAuthenticationContextAccessor _accessor;

    /// <summary>Initializes a new instance of the <see cref="ConnectionHealthRecords"/> class.</summary>
    /// <param name="health">Writes the row.</param>
    /// <param name="accessor">The context the row is written in.</param>
    public ConnectionHealthRecords(IConnectionHealthService health, IAuthenticationContextAccessor accessor)
    {
        _health = health;
        _accessor = accessor;
    }

    /// <inheritdoc />
    /// <remarks>Why the outcome is not kept: the health service logs a row it could not write with its own line, and nobody waits for it.</remarks>
    public async Task Record(ConnectionHealthCheckEntry check, CancellationToken cancellationToken = default)
    {
        var previous = _accessor.Current;
        _accessor.Current = check.TenantId is { } tenant ? new SystemAuthenticationContext(tenant) : new SystemAuthenticationContext();
        try
        {
            _ = await _health.RecordHealthCheck(check.ConnectionId, check.ConnectionName, check.IsHealthy, check.ResponseTimeMs, check.ErrorMessage, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _accessor.Current = previous;
        }
    }
}
