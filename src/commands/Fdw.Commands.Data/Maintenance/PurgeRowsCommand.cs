using System;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Commands.Data;

/// <summary>
/// Deletes the rows of a table older than a moment, at most a stated number of them (FDW-10372). The answer's
/// <see cref="MaintenanceOutcome.Rows"/> is how many it deleted, so a caller sends it again until it deletes fewer than the most.
/// </summary>
[TypeOption(typeof(MaintenanceCommands), "PurgeRows", RestrictToCurrentCompilation = true)]
public sealed class PurgeRowsCommand : MaintenanceCommandBase
{
    /// <summary>Initializes a new instance of the <see cref="PurgeRowsCommand"/> class.</summary>
    /// <param name="table">The table.</param>
    /// <param name="dateColumn">The column that dates a row. A row with no date is kept.</param>
    /// <param name="before">The moment; a row dated earlier is deleted.</param>
    /// <param name="columnTimeZone">The time zone of the column's dates when they have no offset; null for a column whose dates have one.</param>
    /// <param name="mostRows">The most rows to delete.</param>
    /// <param name="timeout">The longest the delete may run; null leaves it to the connection.</param>
    public PurgeRowsCommand(MaintainedObject table, string dateColumn, DateTimeOffset before, string? columnTimeZone, int mostRows, MaintenanceTimeout? timeout)
        : base("PurgeRows", timeout)
    {
        Table = table;
        DateColumn = dateColumn;
        Before = before;
        ColumnTimeZone = columnTimeZone;
        MostRows = mostRows;
    }

    /// <summary>Gets the table.</summary>
    public MaintainedObject Table { get; }

    /// <summary>Gets the column that dates a row.</summary>
    public string DateColumn { get; }

    /// <summary>Gets the moment; a row dated earlier is deleted.</summary>
    public DateTimeOffset Before { get; }

    /// <summary>Gets the time zone of the column's dates when they have no offset; null for a column whose dates have one.</summary>
    public string? ColumnTimeZone { get; }

    /// <summary>Gets the most rows to delete.</summary>
    public int MostRows { get; }

    /// <summary>
    /// Gets the moment in the form of the column's dates: a <see cref="DateTime"/> in <see cref="ColumnTimeZone"/> when it is given,
    /// else a <see cref="DateTimeOffset"/> in UTC.
    /// </summary>
    /// <returns>The value a row's date is compared with.</returns>
    public object BeforeAsColumnDate()
    {
        // Two returns and not one conditional, whose type would be DateTimeOffset: the DateTime would get the offset of the machine.
        if (ColumnTimeZone is null)
        {
            return Before.ToUniversalTime();
        }

        return TimeZoneInfo.ConvertTime(Before, TimeZoneInfo.FindSystemTimeZoneById(ColumnTimeZone)).DateTime;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override IGenericMessage? FirstProblem()
    {
        if (string.IsNullOrWhiteSpace(DateColumn))
        {
            return Problem("it has no date column");
        }

        if (ColumnTimeZone is not null && !TimeZoneInfo.TryFindSystemTimeZoneById(ColumnTimeZone, out _))
        {
            return Problem($"'{ColumnTimeZone}' is not a time zone");
        }

        if (MostRows < 1)
        {
            return Problem($"it may delete at most {MostRows} rows, which is not at least one");
        }

        var incomplete = ObjectProblem(Table, "table");
        return incomplete is null ? base.FirstProblem() : incomplete;
    }
}
