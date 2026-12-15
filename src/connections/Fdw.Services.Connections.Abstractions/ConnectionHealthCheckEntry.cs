using System;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>One test of a connection, as its health history records it (FDW-9639), taken when the test was made.</summary>
/// <param name="ConnectionId">The connection's durable id.</param>
/// <param name="ConnectionName">The connection's name.</param>
/// <param name="IsHealthy">Whether the probe succeeded.</param>
/// <param name="ResponseTimeMs">How long the probe took, in milliseconds.</param>
/// <param name="ErrorMessage">Why the probe failed; none for a probe that succeeded.</param>
/// <param name="TenantId">The tenant the test was made in, which the row is kept under; none for a test made in no tenant.</param>
public sealed record ConnectionHealthCheckEntry(Guid ConnectionId, string ConnectionName, bool IsHealthy, int? ResponseTimeMs, string? ErrorMessage, Guid? TenantId);
