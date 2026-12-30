using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Abstractions.Flow;

/// <summary>Reorganizes or rebuilds indexes by how fragmented they are (FDW-10373).</summary>
[TypeOption(typeof(ComponentTypes), "RebuildIndexes")]
public sealed class RebuildIndexesComponentType : MaintenanceComponentTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="RebuildIndexesComponentType"/> class.</summary>
    public RebuildIndexesComponentType() : base(
        "RebuildIndexes",
        "Rebuild indexes",
        "Reorganizes or rebuilds the indexes of a database by how fragmented each one is.",
        timeoutSeconds: 14400,
        [
            AllTables,
            Tables,
            new StageMember("reorganizePercent", "Number", true, "The fragmentation from which an index is reorganized, in percent. PostgreSQL has no reorganize and leaves such an index as it is."),
            new StageMember("rebuildPercent", "Number", true, "The fragmentation from which an index is rebuilt, in percent; not below reorganizePercent. On SQL Server the table takes no writes while its index is rebuilt."),
            new StageMember("minimumPages", "Number", true, "The smallest index it works on, in pages; a smaller one is left as it is."),
        ])
    {
    }
}
