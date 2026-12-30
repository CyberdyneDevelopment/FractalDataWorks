using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Abstractions.Flow;

/// <summary>Deletes the old rows of a table (FDW-10373).</summary>
[TypeOption(typeof(ComponentTypes), "PurgeRows")]
public sealed class PurgeRowsComponentType : MaintenanceComponentTypeBase
{
    /// <summary>The default for a step without a batch size: the most rows one statement deletes.</summary>
    public const string BatchSizeDefault = "BatchSize";

    /// <summary>Initializes a new instance of the <see cref="PurgeRowsComponentType"/> class.</summary>
    public PurgeRowsComponentType() : base(
        "PurgeRows",
        "Purge rows",
        "Deletes the rows of a table that are older than an age, one batch after another.",
        timeoutSeconds: 300,
        [
            new StageMember("path", "Text", true, "The schema of the table."),
            new StageMember("container", "Text", true, "The table.", SummarisesComponent: true),
            new StageMember("dateColumn", "Text", true, "The column that dates a row. A row with no date is kept."),
            new StageMember("ageDays", "Number", true, "The age from which a row is deleted, in days of 24 hours before the step starts."),
            new StageMember("timeZone", "Text", false, "The time zone the column's dates are in, for example America/Chicago. Required for dates with no offset and refused for dates with one."),
            new StageMember("batchSize", "Number", false, "The most rows one statement deletes; absent, the default of this kind of step applies."),
            new StageMember("resultVariable", "Variable", false, "A declared Int32 variable set to the number of rows deleted."),
        ],
        (BatchSizeDefault, 5000))
    {
    }
}
