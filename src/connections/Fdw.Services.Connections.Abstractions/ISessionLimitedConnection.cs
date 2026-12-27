using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>A connection whose sessions can be kept inside the database it is configured with (FDW-10829).</summary>
/// <remarks>The connection provider asks it of every connection it gives out for general use, before anything runs on it.</remarks>
public interface ISessionLimitedConnection
{
    /// <summary>Keeps every session this connection opens from now on inside its own database.</summary>
    /// <param name="platformConnections">Reads the connections the platform keeps its own rows on.</param>
    void KeepSessionsInOwnDatabase(
        Func<CancellationToken, Task<IGenericResult<IReadOnlyList<IConnectionImplementationConfiguration>>>> platformConnections);
}
