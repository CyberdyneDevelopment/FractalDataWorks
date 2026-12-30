using System.Collections.Generic;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Commands.Data;

/// <summary>
/// Reorganizes or rebuilds the indexes of a database by how fragmented each one is (FDW-10372).
/// </summary>
[TypeOption(typeof(MaintenanceCommands), "RebuildIndexes", RestrictToCurrentCompilation = true)]
public sealed class RebuildIndexesCommand : TableMaintenanceCommandBase
{
    /// <summary>Initializes a new instance of the <see cref="RebuildIndexesCommand"/> class.</summary>
    /// <param name="allTables">Whether the indexes of every table are looked at.</param>
    /// <param name="tables">The tables whose indexes are looked at, when not all.</param>
    /// <param name="reorganizePercent">The fragmentation, in percent, from which an index is reorganized.</param>
    /// <param name="rebuildPercent">The fragmentation, in percent, from which an index is rebuilt.</param>
    /// <param name="minimumPages">The pages an index has at least; a smaller one is left alone.</param>
    /// <param name="timeout">The longest the work on one index may run; null leaves it to the connection.</param>
    public RebuildIndexesCommand(
        bool allTables, IReadOnlyList<MaintainedObject> tables, decimal reorganizePercent, decimal rebuildPercent, int minimumPages, MaintenanceTimeout? timeout)
        : base("RebuildIndexes", allTables, tables, timeout)
    {
        ReorganizePercent = reorganizePercent;
        RebuildPercent = rebuildPercent;
        MinimumPages = minimumPages;
    }

    /// <summary>Gets the fragmentation, in percent, from which an index is reorganized.</summary>
    public decimal ReorganizePercent { get; }

    /// <summary>Gets the fragmentation, in percent, from which an index is rebuilt.</summary>
    public decimal RebuildPercent { get; }

    /// <summary>Gets the pages an index has at least; a smaller one is left alone.</summary>
    public int MinimumPages { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override IGenericMessage? FirstProblem()
    {
        if (ReorganizePercent < 0 || RebuildPercent > 100 || ReorganizePercent > RebuildPercent)
        {
            return Problem($"its percents are {ReorganizePercent} to reorganize and {RebuildPercent} to rebuild; both are from 0 to 100, and the first is not above the second");
        }

        return MinimumPages < 0 ? Problem($"its smallest index has {MinimumPages} pages, which is below zero") : base.FirstProblem();
    }
}
