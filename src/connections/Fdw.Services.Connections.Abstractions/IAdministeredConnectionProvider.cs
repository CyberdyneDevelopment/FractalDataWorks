using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>The connections as their administration opens them: to test one, to check its health, or to grant it (FDW-10801).</summary>
/// <remarks>
/// A connection granted for a purpose is given here and refused by <see cref="IConnectionProvider"/> and <see cref="IDataConnectionProvider"/>.
/// Nothing that reads or writes a person's data through a connection takes it from here.
/// </remarks>
public interface IAdministeredConnectionProvider
{
    /// <summary>Gets a connection by name.</summary>
    /// <param name="name">The connection's name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The connection, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IGenericConnection>> Get(string name, CancellationToken cancellationToken = default);

    /// <summary>Gets a connection by identity.</summary>
    /// <param name="id">The connection's identity.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The connection, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IGenericConnection>> Get(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Builds a connection from a configuration that is not stored, or not stored yet.</summary>
    /// <param name="configuration">The connection's configuration.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The connection, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IGenericConnection>> Get(IGenericConfiguration configuration, CancellationToken cancellationToken = default);
}
