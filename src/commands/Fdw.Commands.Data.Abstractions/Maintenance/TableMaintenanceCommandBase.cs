using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>The base of a maintenance command that works on tables (FDW-10372): some of them, or all of them.</summary>
public abstract class TableMaintenanceCommandBase : MaintenanceCommandBase
{
    /// <summary>Initializes a new instance of the <see cref="TableMaintenanceCommandBase"/> class.</summary>
    /// <param name="commandType">The command's name in <see cref="MaintenanceCommands"/>.</param>
    /// <param name="allTables">Whether the command works on every table of the database.</param>
    /// <param name="tables">The tables, when it does not work on all.</param>
    /// <param name="timeout">The longest any one statement may run; null leaves it to the connection.</param>
    protected TableMaintenanceCommandBase(string commandType, bool allTables, IReadOnlyList<MaintainedObject> tables, MaintenanceTimeout? timeout)
        : base(commandType, timeout)
    {
        AllTables = allTables;
        Tables = tables;
    }

    /// <summary>Gets a value indicating whether the command works on every table of the database.</summary>
    public bool AllTables { get; }

    /// <summary>Gets the tables, when the command does not work on all.</summary>
    public IReadOnlyList<MaintainedObject> Tables { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override IGenericMessage? FirstProblem()
    {
        // Why both are refused: a list that is empty by mistake must not become every table, and a list beside "all" says two things.
        if (AllTables == (Tables.Count > 0))
        {
            return Problem(AllTables ? "it is for all tables and also lists tables" : "it lists no table and is not for all tables");
        }

        var incomplete = Tables.Select(table => ObjectProblem(table, "table")).FirstOrDefault(problem => problem is not null);
        if (incomplete is not null)
        {
            return incomplete;
        }

        var twice = Tables.GroupBy(table => $"{table.Path}.{table.Name}", StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        return twice is null ? base.FirstProblem() : Problem($"the table '{twice.Key}' is listed twice");
    }
}
