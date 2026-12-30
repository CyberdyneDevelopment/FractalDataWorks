using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>Refuses a connection granted for a purpose (FDW-10801), or one that serves the platform's own rows (FDW-10819), where data is read or written in general.</summary>
public interface IConnectionPurposeGate
{
    /// <summary>Checks that the host's schema declares what the gate reads. A host asks it once, at start.</summary>
    /// <returns>Success, or the coded refusal that says which container to declare.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Result Declared();

    /// <summary>Admits or refuses a connection by name.</summary>
    /// <param name="connectionName">The connection's name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success when it is granted for no purpose, the coded failure <c>ConnectionServesPurpose</c> when it is, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> Admit(string connectionName, CancellationToken cancellationToken = default);

    /// <summary>Admits or refuses a connection by identity.</summary>
    /// <param name="connectionId">The connection's identity.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>As by name; Success when no current connection has the identity, as there is none to open.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> Admit(Guid connectionId, CancellationToken cancellationToken = default);

    /// <summary>Says whether a connection serves a data store the platform keeps its own rows in (FDW-10819).</summary>
    /// <param name="connectionId">The connection's identity.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it does, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<bool>> HoldsPlatformRows(Guid connectionId, CancellationToken cancellationToken = default);

    /// <summary>Admits or refuses a connection for data that is not the platform's (FDW-10819).</summary>
    /// <param name="connectionId">The connection's identity.</param>
    /// <param name="dataStoreId">The data store that is saved with the connection, admitted when it is the platform's own; null when a connection is opened.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, the coded failure <c>ConnectionHoldsPlatformRows</c>, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> AdmitOwnData(Guid connectionId, Guid? dataStoreId = null, CancellationToken cancellationToken = default);

    /// <summary>Reads the connections the platform keeps its own rows on: those the host declares, and those of its stored data stores (FDW-10829).</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The configurations, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IReadOnlyList<IConnectionImplementationConfiguration>>> PlatformConnections(CancellationToken cancellationToken = default);

    /// <summary>Admits or refuses another name for a connection: a grant holds the name, so a connection that serves a purpose keeps it.</summary>
    /// <param name="connectionName">The name the connection has.</param>
    /// <param name="newName">The name it is to have.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success when it serves no purpose, the coded failure <c>ConnectionKeepsItsName</c> when it does, or the failure of the read, which is made anew.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> AdmitRename(string connectionName, string newName, CancellationToken cancellationToken = default);
}
