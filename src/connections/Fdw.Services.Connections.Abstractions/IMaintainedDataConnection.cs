using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>
/// A connection whose database can be maintained: its indexes, statistics, logs and old rows (FDW-10372).
/// </summary>
/// <remarks>
/// The script extension of a database connection (<see cref="IScriptedConnectionType"/>) implements it beside <see cref="IScriptedDataConnection"/>.
/// The work runs in the database the connection is configured with, outside a transaction.
/// </remarks>
public interface IMaintainedDataConnection
{
    /// <summary>Executes a maintenance command.</summary>
    /// <param name="command">The maintenance command.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>What was done, or why it was refused or failed.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<MaintenanceOutcome>> Execute(IMaintenanceCommand command, CancellationToken cancellationToken = default);
}
