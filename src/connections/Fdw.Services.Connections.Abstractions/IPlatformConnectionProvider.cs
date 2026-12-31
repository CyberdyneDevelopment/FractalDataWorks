using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>The connections as the platform's own services open them (FDW-10819).</summary>
/// <remarks>
/// The connection of a data store the platform keeps its own rows in is given here and refused by <see cref="IConnectionProvider"/> and
/// <see cref="IDataConnectionProvider"/>. A connection granted for a purpose is refused here too. The data gateways take a connection from here for a
/// service that asks for <c>DataGatewayNames.HostServices</c>, and the ETL gateway for the global tenant's maintenance. Nothing else does.
/// </remarks>
public interface IPlatformConnectionProvider
{
    /// <summary>Gets a data connection by name.</summary>
    /// <param name="name">The connection's name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The connection, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IDataConnection>> Get(string name, CancellationToken cancellationToken = default);

    /// <summary>Gets a data connection by identity.</summary>
    /// <param name="id">The connection's identity.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The connection, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IDataConnection>> Get(Guid id, CancellationToken cancellationToken = default);
}
