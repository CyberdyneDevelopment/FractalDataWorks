using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>
/// Whose a connection is (FDW-9498): the tenant of its row. The connection provider does not return it, because a domain row carries identity and nothing else, so code
/// that acts for a connection's own tenant without a caller (the health monitor judging a check of it) reads it here.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IConnectionTenants
{
    /// <summary>Reads the tenant a connection's current row belongs to.</summary>
    /// <param name="connectionId">The logical Id of the connection.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The tenant; a failure when the connection is not there to this reader or the read fails, never a stand-in tenant.</returns>
    Task<Result<Guid>> TenantOf(Guid connectionId, CancellationToken cancellationToken = default);
}
