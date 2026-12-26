using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>Refuses a connection granted for a purpose where data is read or written in general (FDW-10801).</summary>
public interface IConnectionPurposeGate
{
    /// <summary>Checks that the host's schema declares what the gate reads. A host asks it once, at start.</summary>
    /// <returns>Success, or the coded refusal that says which container to declare.</returns>
    IGenericResult Declared();

    /// <summary>Admits or refuses a connection by name.</summary>
    /// <param name="connectionName">The connection's name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success when it is granted for no purpose, the coded failure <c>ConnectionServesPurpose</c> when it is, or the failure of the read.</returns>
    Task<IGenericResult> Admit(string connectionName, CancellationToken cancellationToken = default);

    /// <summary>Admits or refuses a connection by identity.</summary>
    /// <param name="connectionId">The connection's identity.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>As by name; Success when no current connection has the identity, as there is none to open.</returns>
    Task<IGenericResult> Admit(Guid connectionId, CancellationToken cancellationToken = default);

    /// <summary>Admits or refuses another name for a connection: a grant holds the name, so a connection that serves a purpose keeps it.</summary>
    /// <param name="connectionName">The name the connection has.</param>
    /// <param name="newName">The name it is to have.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success when it serves no purpose, the coded failure <c>ConnectionKeepsItsName</c> when it does, or the failure of the read, which is made anew.</returns>
    Task<IGenericResult> AdmitRename(string connectionName, string newName, CancellationToken cancellationToken = default);
}
