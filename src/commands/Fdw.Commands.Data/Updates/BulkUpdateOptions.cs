using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Logging;
using Fdw.Messages;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Results;

namespace Fdw.Commands.Data.Updates;

/// <summary>
/// The configuration of a <see cref="BulkUpdateCommand{T}"/>: the columns that identify the row each source row updates,
/// and the columns written to it. A connection stages every source row's key and write columns and updates the matched
/// rows in one set-based statement (FDW-4953).
/// </summary>
public sealed class BulkUpdateOptions
{
    /// <summary>Initializes a new instance of the <see cref="BulkUpdateOptions"/> class.</summary>
    /// <param name="keyColumns">The columns whose values select the row a source row updates.</param>
    /// <param name="writeColumns">The columns written to the matched row. A key column listed here is matched on, never set.</param>
    public BulkUpdateOptions(IReadOnlyList<string> keyColumns, IReadOnlyList<string> writeColumns)
    {
        KeyColumns = keyColumns;
        WriteColumns = writeColumns;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BulkUpdateOptions"/> class whose write columns are chosen by a selection (FDW-8719): a column list, a
    /// datum type list or all, with what the update does with a null value.
    /// </summary>
    /// <param name="keyColumns">The columns whose values select the row a source row updates.</param>
    /// <param name="selection">The selection the connection resolves against the container and the rows (<see cref="WithResolvedColumns"/>).</param>
    public BulkUpdateOptions(IReadOnlyList<string> keyColumns, UpdateFieldSelection selection)
    {
        KeyColumns = keyColumns;
        WriteColumns = [];
        Selection = selection;
    }

    private BulkUpdateOptions(IReadOnlyList<string> keyColumns, IReadOnlyList<string> writeColumns, UpdateNullHandlingBase? nullHandling)
    {
        KeyColumns = keyColumns;
        WriteColumns = writeColumns;
        NullHandling = nullHandling;
    }

    /// <summary>Gets the columns whose values select the row a source row updates.</summary>
    public IReadOnlyList<string> KeyColumns { get; }

    /// <summary>Gets the columns written to the matched row; empty until a selection is resolved.</summary>
    public IReadOnlyList<string> WriteColumns { get; }

    /// <summary>Gets the selection that chooses the write columns, or <see langword="null"/> when they are listed.</summary>
    public UpdateFieldSelection? Selection { get; }

    /// <summary>
    /// Gets what the update does with a null value in a source row, or <see langword="null"/> for options that list their columns (a null is written).
    /// Set once the selection is resolved.
    /// </summary>
    public UpdateNullHandlingBase? NullHandling { get; }

    /// <summary>Makes the options a connection runs: the same key columns and null handling with the write columns its selection resolved to.</summary>
    /// <param name="writeColumns">The columns the selection resolved to.</param>
    /// <returns>Options that list their columns.</returns>
    public BulkUpdateOptions WithResolvedColumns(IReadOnlyList<string> writeColumns) => new(KeyColumns, writeColumns, Selection?.NullHandling);

    /// <summary>Gets the write columns that are set: the write columns that are not key columns, in order.</summary>
    public IReadOnlyList<string> SetColumns
        => WriteColumns.Where(column => !KeyColumns.Contains(column, StringComparer.OrdinalIgnoreCase)).ToList();

    /// <summary>Gets every column a source row carries for the update: the key columns, then the set columns.</summary>
    public IReadOnlyList<string> StagedColumns => [.. KeyColumns, .. SetColumns];

    /// <summary>Says what is wrong with these options, or nothing when they are consistent.</summary>
    /// <returns>The first problem, or <see langword="null"/>.</returns>
    [ReturnsResultCodeRange(22070, 22073)]
    public IGenericMessage? FirstProblem()
    {
        if (KeyColumns.Count == 0)
            return BulkUpdateOptionsLog<BulkUpdateOptions>.KeyColumnsMissing(NullLogger<BulkUpdateOptions>.Instance);
        if (KeyColumns.Any(string.IsNullOrWhiteSpace) || WriteColumns.Any(string.IsNullOrWhiteSpace))
            return BulkUpdateOptionsLog<BulkUpdateOptions>.ColumnUnnamed(NullLogger<BulkUpdateOptions>.Instance);
        if (KeyColumns.Distinct(StringComparer.OrdinalIgnoreCase).Count() != KeyColumns.Count
            || WriteColumns.Distinct(StringComparer.OrdinalIgnoreCase).Count() != WriteColumns.Count)
            return BulkUpdateOptionsLog<BulkUpdateOptions>.ColumnListedTwice(NullLogger<BulkUpdateOptions>.Instance);
        return SetColumns.Count == 0
            ? BulkUpdateOptionsLog<BulkUpdateOptions>.NoColumnSet(NullLogger<BulkUpdateOptions>.Instance)
            : null;
    }
}
