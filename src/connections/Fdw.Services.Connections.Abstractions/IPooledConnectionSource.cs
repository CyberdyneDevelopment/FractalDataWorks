using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>
/// A connection that can hand out an open pooled session for callers that need raw
/// ADO rather than the command/translator path.
/// </summary>
/// <remarks>
/// Why this exists: schema discovery and the data vaults are backend-specific ADO that lives in the
/// framework, while the connection implementations they run against are reference packages. Taking
/// the concrete connection as a parameter pinned the framework to one backend's implementation
/// package and required a connection-type test — exactly what the "connection type is invisible
/// above the connection layer" rule forbids. Declaring the seam here lets those callers depend on
/// an abstraction while every implementation is free to ship elsewhere.
/// <para>
/// It extends <see cref="IGenericConnection"/> so a caller that needs both the connection lifecycle
/// and raw ADO takes ONE parameter rather than a connection plus a cast.
/// </para>
/// <para>
/// The session holds a <see cref="DbConnection"/> so this package takes no driver dependency. A
/// caller needing provider-specific ADO casts to its own provider type — a BCL cast, not a
/// reference to the connection's package.
/// </para>
/// <para>
/// The session is open, and limited to the connection's own database when the connection is (FDW-10829). The caller disposes the
/// session and never the provider connection alone.
/// </para>
/// </remarks>
public interface IPooledConnectionSource : IGenericConnection
{
    /// <summary>Opens a session. ADO.NET pools by connection string, so repeated calls are cheap.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The open session, or the coded refusal. An error of the server is thrown, as the provider's own open throws it.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IPooledSession>> OpenSession(CancellationToken cancellationToken = default);
}
