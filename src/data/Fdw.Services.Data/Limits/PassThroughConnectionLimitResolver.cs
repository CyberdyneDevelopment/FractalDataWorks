using System.Collections.Generic;
using System.Threading;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Data.Limits;

/// <summary>
/// Default <see cref="IConnectionLimitResolver"/> that returns an empty list for all connections,
/// effectively disabling limit enforcement.
///
/// This resolver is registered by the Implementation when no domain-specific resolver has
/// been registered. It is replaced at runtime by any IConnectionLimitResolver registered with
/// higher priority (e.g., the configuration-backed resolver in Services.Connections.MsSql).
/// </summary>
public sealed class PassThroughConnectionLimitResolver : IConnectionLimitResolver
{
    private static readonly Result<IReadOnlyList<ConnectionLimitConfiguration>> _empty =
        Result<IReadOnlyList<ConnectionLimitConfiguration>>.Succeeded((IReadOnlyList<ConnectionLimitConfiguration>)[]);

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public Result<IReadOnlyList<ConnectionLimitConfiguration>> Resolve(
        string connectionName,
        CancellationToken cancellationToken = default)
        => _empty;
}
