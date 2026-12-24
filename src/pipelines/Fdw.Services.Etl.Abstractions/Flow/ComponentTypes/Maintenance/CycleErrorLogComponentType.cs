using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Abstractions.Flow;

/// <summary>Starts a new database error log (FDW-10373).</summary>
[TypeOption(typeof(ComponentTypes), "CycleErrorLog")]
public sealed class CycleErrorLogComponentType : MaintenanceComponentTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="CycleErrorLogComponentType"/> class.</summary>
    public CycleErrorLogComponentType() : base(
        "CycleErrorLog",
        "Cycle error log",
        "Starts a new SQL Server error log, so the current one is closed and the oldest is removed.",
        timeoutSeconds: 60,
        [
            new StageMember("procedure", "Text", false, "The procedure that cycles the log, as schema.procedure. Absent, sp_cycle_errorlog is run, which SQL Server allows to sysadmin only.", SummarisesComponent: true),
        ])
    {
    }
}
