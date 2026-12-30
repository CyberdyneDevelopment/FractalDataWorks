using Fdw.Results;
using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.ValueSources;
using Fdw.Commands.Data.Logging;
using Fdw.Messages;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Commands.Data.Upserts;

/// <summary>
/// The configuration of an upsert or bulk upsert: which columns match a row, which decide whether it changed,
/// which are written, and the optional versioned-history behaviour (which carries the insert-only rule).
/// </summary>
/// <remarks>
/// Everything is a column name the caller passes; nothing here names a specific table or column. A connection
/// type's translator checks every name against the target container's schema and quotes it.
/// </remarks>
public sealed class UpsertOptions
{
    /// <summary>
    /// Initializes a new instance of the <see cref="UpsertOptions"/> class.
    /// </summary>
    /// <param name="keyColumns">The columns that match a source row to a target row; at least one.</param>
    /// <param name="compareColumns">The columns that decide whether a matched row changed; empty means every matched row is updated.</param>
    /// <param name="writeColumns">The columns written from the source rows; includes every key and compare column.</param>
    public UpsertOptions(
        IReadOnlyList<string> keyColumns,
        IReadOnlyList<string> compareColumns,
        IReadOnlyList<string> writeColumns)
    {
        KeyColumns = keyColumns;
        CompareColumns = compareColumns;
        WriteColumns = writeColumns;
    }

    /// <summary>Gets the columns that match a source row to a target row.</summary>
    public IReadOnlyList<string> KeyColumns { get; }

    /// <summary>Gets the columns that decide whether a matched row changed; empty means every matched row counts as changed.</summary>
    public IReadOnlyList<string> CompareColumns { get; }

    /// <summary>Gets the columns written from the source rows.</summary>
    public IReadOnlyList<string> WriteColumns { get; }

    /// <summary>Gets the versioned-history options, or <see langword="null"/> to update changed rows in place.</summary>
    public VersioningOptions? Versioning { get; init; }

    /// <summary>
    /// Gets the columns filled from a value source on INSERT instead of from the source rows (for example a sequence
    /// number or a load timestamp), or <see langword="null"/> for none.
    /// </summary>
    public IReadOnlyList<ColumnValueBinding>? ValueSources { get; init; }

    /// <summary>
    /// Describes the first thing wrong with these options, or returns <see langword="null"/> when they are
    /// consistent. Names are checked against the target's schema by the translator, not here.
    /// </summary>
    /// <returns>The reason, as a message, or <see langword="null"/>.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public IGenericMessage? FirstProblem()
    {
        if (KeyColumns.Count == 0)
            return UpsertOptionsLog<UpsertOptions>.KeyColumnsMissing(NullLogger<UpsertOptions>.Instance);
        if (WriteColumns.Count == 0)
            return UpsertOptionsLog<UpsertOptions>.WriteColumnsMissing(NullLogger<UpsertOptions>.Instance);
        if (HasDuplicate(KeyColumns) || HasDuplicate(CompareColumns) || HasDuplicate(WriteColumns))
            return UpsertOptionsLog<UpsertOptions>.ColumnListedTwice(NullLogger<UpsertOptions>.Instance);

        var missing = KeyColumns.Concat(CompareColumns)
            .FirstOrDefault(c => !WriteColumns.Contains(c, StringComparer.OrdinalIgnoreCase));
        if (missing is not null)
            return UpsertOptionsLog<UpsertOptions>.MatchColumnNotWritten(NullLogger<UpsertOptions>.Instance, missing);

        return VersioningProblem() ?? ValueSourcesProblem();
    }

    private static bool HasDuplicate(IReadOnlyCollection<string> columns) =>
        columns.Distinct(StringComparer.OrdinalIgnoreCase).Count() != columns.Count;

    [ReturnsResultCodeRange(22054, 22057)]
    private IGenericMessage? VersioningProblem()
    {
        if (Versioning is null)
            return null;
        var named = new List<string> { Versioning.EffectiveFromColumn, Versioning.EffectiveToColumn };
        if (Versioning.CurrentFlagColumn is not null)
            named.Add(Versioning.CurrentFlagColumn);
        if (named.Any(string.IsNullOrWhiteSpace))
            return UpsertOptionsLog<UpsertOptions>.VersioningColumnUnnamed(NullLogger<UpsertOptions>.Instance);
        if (HasDuplicate(named))
            return UpsertOptionsLog<UpsertOptions>.VersioningColumnsNotDistinct(NullLogger<UpsertOptions>.Instance);
        var written = WriteColumns.FirstOrDefault(c => named.Contains(c, StringComparer.OrdinalIgnoreCase));
        if (written is not null)
            return UpsertOptionsLog<UpsertOptions>.VersioningColumnWritten(NullLogger<UpsertOptions>.Instance, written);
        return InsertOnlyProblem(Versioning.InsertOnlyRule);
    }

    [ReturnsResultCodes(22057)]
    private static IGenericMessage? InsertOnlyProblem(InsertOnlyRule? rule) =>
        rule is not null && (string.IsNullOrWhiteSpace(rule.Column) || rule.Value is null)
            ? UpsertOptionsLog<UpsertOptions>.InsertOnlyRuleIncomplete(NullLogger<UpsertOptions>.Instance)
            : null;

    [ReturnsResultCodeRange(22058, 22059)]
    private IGenericMessage? ValueSourcesProblem()
    {
        if (ValueSources is null)
            return null;
        var both = ValueSources.Select(v => v.Column).FirstOrDefault(c => WriteColumns.Contains(c, StringComparer.OrdinalIgnoreCase));
        if (both is not null)
            return UpsertOptionsLog<UpsertOptions>.ValueSourceColumnWritten(NullLogger<UpsertOptions>.Instance, both);
        var twice = ValueSources.GroupBy(v => v.Column, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        return twice is null
            ? null
            : UpsertOptionsLog<UpsertOptions>.ValueSourceRepeated(NullLogger<UpsertOptions>.Instance, twice.Key);
    }
}
