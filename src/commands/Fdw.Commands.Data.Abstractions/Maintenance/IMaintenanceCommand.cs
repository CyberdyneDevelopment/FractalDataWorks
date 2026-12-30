using Fdw.Abstractions;
using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>
/// A command that maintains a database, such as an index rebuild or a log backup (FDW-10372). It is not a <see cref="IDataCommand"/>:
/// every connection answers a data command, and only a database that can do the work answers this one.
/// </summary>
/// <remarks>It answers a <see cref="MaintenanceOutcome"/>: what was done, and to what.</remarks>
public interface IMaintenanceCommand : IGenericCommand
{
    /// <summary>Gets the longest any one statement of the command may run; null leaves it to the connection.</summary>
    MaintenanceTimeout? Timeout { get; }

    /// <summary>Lists what is wrong with the command itself, before any store is reached.</summary>
    /// <returns>The first problem, as a message, or null when the command is sound.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    IGenericMessage? FirstProblem();
}
