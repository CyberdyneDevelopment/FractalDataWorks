using System;
using Fdw.Commands.Data.Abstractions.Logging;
using Fdw.Messages;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Results;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>The base of the maintenance commands (FDW-10372).</summary>
public abstract class MaintenanceCommandBase : IMaintenanceCommand
{
    /// <summary>Initializes a new instance for the Empty sentinel of <see cref="MaintenanceCommands"/>.</summary>
    protected MaintenanceCommandBase()
        : this("NotFound", null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="MaintenanceCommandBase"/> class.</summary>
    /// <param name="commandType">The command's name in <see cref="MaintenanceCommands"/>.</param>
    /// <param name="timeout">The longest any one statement may run; null leaves it to the connection.</param>
    protected MaintenanceCommandBase(string commandType, MaintenanceTimeout? timeout)
    {
        CommandId = Guid.NewGuid();
        CreatedAt = DateTime.UtcNow;
        CommandType = commandType;
        Timeout = timeout;

        MaintenanceCommandBaseLog<MaintenanceCommandBase>.CommandCreated(NullLogger<MaintenanceCommandBase>.Instance, CommandId, CommandType);
    }

    /// <inheritdoc />
    public Guid CommandId { get; }

    /// <inheritdoc />
    public DateTime CreatedAt { get; }

    /// <inheritdoc />
    public string CommandType { get; }

    /// <inheritdoc />
    public string Category => "Maintenance";

    /// <inheritdoc />
    public MaintenanceTimeout? Timeout { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public virtual IGenericMessage? FirstProblem()
    {
        if (Timeout is null)
        {
            return null;
        }

        if (Timeout.Length <= TimeSpan.Zero)
        {
            return Problem("its timeout is not longer than zero");
        }

        return string.IsNullOrWhiteSpace(Timeout.Owner) ? Problem("its timeout does not say who set it") : null;
    }

    /// <summary>Answers what is wrong with the path and the name of a table or a procedure.</summary>
    /// <param name="maintained">The table or procedure.</param>
    /// <param name="kind">The word for it in the message: <c>table</c> or <c>procedure</c>.</param>
    /// <returns>The problem, or null when both are given.</returns>
    [ReturnsResultCodes(21009)]
    protected static IGenericMessage? ObjectProblem(MaintainedObject maintained, string kind)
        => string.IsNullOrWhiteSpace(maintained.Path) || string.IsNullOrWhiteSpace(maintained.Name)
            ? Problem($"the {kind} '{maintained.Path}.{maintained.Name}' has no path or no name")
            : null;

    /// <summary>Answers <paramref name="reason"/> as the command's problem message.</summary>
    /// <param name="reason">What is wrong with the command, in words.</param>
    /// <returns>The message.</returns>
    [ReturnsResultCodes(21009)]
    protected static IGenericMessage Problem(string reason)
        => MaintenanceCommandBaseLog<MaintenanceCommandBase>.CommandUnsound(NullLogger<MaintenanceCommandBase>.Instance, reason);
}
