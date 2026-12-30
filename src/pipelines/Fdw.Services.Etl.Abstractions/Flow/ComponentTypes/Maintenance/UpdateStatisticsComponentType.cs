using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Abstractions.Flow;

/// <summary>Refreshes the statistics of tables (FDW-10373).</summary>
[TypeOption(typeof(ComponentTypes), "UpdateStatistics")]
public sealed class UpdateStatisticsComponentType : MaintenanceComponentTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="UpdateStatisticsComponentType"/> class.</summary>
    public UpdateStatisticsComponentType() : base(
        "UpdateStatistics",
        "Update statistics",
        "Refreshes the statistics the database plans its queries with.",
        timeoutSeconds: 3600,
        [
            AllTables,
            Tables,
        ])
    {
    }
}
