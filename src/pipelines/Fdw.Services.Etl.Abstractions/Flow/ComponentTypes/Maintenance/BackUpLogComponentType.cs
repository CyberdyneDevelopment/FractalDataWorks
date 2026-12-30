using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Abstractions.Flow;

/// <summary>Backs up the transaction log of a database (FDW-10373).</summary>
[TypeOption(typeof(ComponentTypes), "BackUpLog")]
public sealed class BackUpLogComponentType : MaintenanceComponentTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="BackUpLogComponentType"/> class.</summary>
    public BackUpLogComponentType() : base(
        "BackUpLog",
        "Back up log",
        "Backs up the transaction log of a SQL Server database.",
        timeoutSeconds: 3600,
        [
            new StageMember("destination", "Text", true, "The file the backup is written to, as the database server sees it; a backup is added to a file that exists. It may name variables in double braces, read when the step runs.", ReadsWhenStepRuns: true, SummarisesComponent: true),
        ])
    {
    }
}
