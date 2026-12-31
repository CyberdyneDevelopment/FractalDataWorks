using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>Refuses a name that a current grant holds (FDW-11041).</summary>
public interface IConnectionNameGate
{
    /// <summary>Admits or refuses a name for a connection that does not have it: a current grant still holds its connection's name after that connection is removed.</summary>
    /// <param name="connectionName">The name a connection is to take.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success when no current grant holds the name, the coded failure <c>ConnectionNameGranted</c> when one does, or the failure of the read, which is made anew.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> AdmitName(string connectionName, CancellationToken cancellationToken = default);
}
