using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>
/// Interface for Fdw framework connections.
/// Provides a framework-specific interface for connection implementations.
/// </summary>
public interface IGenericConnection : IDisposable, IServiceOption
{
    /// <summary>
    /// Tests connectivity to the underlying resource.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A result indicating whether the connection test succeeded.</returns>
    [ReturnsResultCodeRange(30000, 39999)]
    [ReturnsResultCodeRange(50000, 119999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> TestConnection(CancellationToken cancellationToken = default);
}