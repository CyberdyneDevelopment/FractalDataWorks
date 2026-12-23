using System.Collections.Generic;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;

namespace Fdw.Commands.Data;

/// <summary>Refreshes the statistics the database plans its queries with (FDW-10372).</summary>
[TypeOption(typeof(MaintenanceCommands), "UpdateStatistics", RestrictToCurrentCompilation = true)]
public sealed class UpdateStatisticsCommand : TableMaintenanceCommandBase
{
    /// <summary>Initializes a new instance of the <see cref="UpdateStatisticsCommand"/> class.</summary>
    /// <param name="allTables">Whether the statistics of every table are refreshed.</param>
    /// <param name="tables">The tables, when not all.</param>
    /// <param name="timeout">The longest the work on one table may run; null leaves it to the connection.</param>
    public UpdateStatisticsCommand(bool allTables, IReadOnlyList<MaintainedObject> tables, MaintenanceTimeout? timeout)
        : base("UpdateStatistics", allTables, tables, timeout)
    {
    }
}
