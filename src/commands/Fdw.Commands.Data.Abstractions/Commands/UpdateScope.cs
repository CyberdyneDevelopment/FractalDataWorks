using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Rows;
using Fdw.Schema;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>
/// The rule every update translator applies before it builds a statement (FDW-8698): an update never writes a field its read did not return.
/// </summary>
/// <remarks>
/// A read returns only the fields its datum types say (Metadata, Descriptive and DbKey only when asked for), so a record read and written back whole holds
/// defaults where the read withheld a field, and every such field was set to its default: an execution item's TenantId to the empty id on each state change.
/// So an update writes the fields it states (<see cref="IStatedFieldsCommand"/>); a record built only to update (<see cref="UpdateRecordAttribute"/>) writes the
/// fields it carries; any other record is written as it stands only when it carries no field a read withholds, and is refused otherwise, never written.
/// An update may instead select its fields by column list, datum type list or all, and say whether a null value is written (<see cref="UpdateFieldSelection"/>, FDW-8719).
/// </remarks>
public static class UpdateScope
{
    /// <summary>Says which of <paramref name="updatable"/> an update writes, or why it may not run.</summary>
    /// <param name="command">The update.</param>
    /// <param name="record">Its record: an entity or a dictionary of column values.</param>
    /// <param name="fields">Every field of the container.</param>
    /// <param name="updatable">The container's fields an update may set (no key, identity, computed or system-provided field).</param>
    /// <returns>The fields it writes, or the problem.</returns>
    /// <remarks>
    /// A stated field the store writes itself (a key, identity, computed or system-provided field) is not written, as it never was; a stated name the
    /// container does not have, or one its record does not carry, is refused.
    /// </remarks>
    public static UpdateFieldChoice Of(IDataCommand command, object record, IReadOnlyList<IField> fields, IReadOnlyList<IField> updatable)
    {
        if (command is IStatedFieldsCommand stated && (stated.Sets is not null || stated.Selection is not null))
            return OfStated(stated.Sets, stated.Selection, record, fields, updatable);

        if (record.GetType().IsDefined(typeof(UpdateRecordAttribute), inherit: false))
            return new UpdateFieldChoice(updatable, null);

        var withheld = updatable.Where(field => !field.Role.IsDefaultResult && Carries(record, field.Name)).Select(field => field.Name).ToList();
        return withheld.Count == 0
            ? new UpdateFieldChoice(updatable, null)
            : Refused($"it states no fields and its record carries {string.Join(", ", withheld)}, which a read returns only when asked for, so writing the record back could blank them: state the fields it sets");
    }

    /// <summary>
    /// Says which of <paramref name="updatable"/> an update that states its fields writes, for a connection that holds the statement apart from a command
    /// (FDW-8719): the column list, the selection, or both, which is refused.
    /// </summary>
    /// <param name="sets">The columns the update lists, or <see langword="null"/>.</param>
    /// <param name="selection">The selection the update states, or <see langword="null"/>.</param>
    /// <param name="record">Its record: an entity or a dictionary of column values.</param>
    /// <param name="fields">Every field of the container.</param>
    /// <param name="updatable">The container's fields an update may set.</param>
    /// <returns>The fields it writes, or the problem.</returns>
    public static UpdateFieldChoice OfStated(
        IReadOnlyList<string>? sets, UpdateFieldSelection? selection, object record, IReadOnlyList<IField> fields, IReadOnlyList<IField> updatable)
    {
        if (selection is null)
            return Stated(sets ?? [], record, fields, updatable);

        return sets is null
            ? Selected(selection, record, fields, updatable)
            : Refused("it states its fields two ways, as a list of columns and as a selection: state them one way");
    }

    /// <summary>
    /// Says why an update may not run on a connection that writes a whole record and cannot write only some of its fields, or nothing when it may.
    /// </summary>
    /// <param name="command">The update.</param>
    /// <returns>The problem, or <see langword="null"/> when the update states no fields.</returns>
    /// <remarks>Such a connection's reads return every field, so writing back what it read blanks nothing; a statement of fields it cannot keep is refused, never ignored.</remarks>
    public static string? WholeRecordProblem(IDataCommand command) =>
        command is IStatedFieldsCommand { Sets: not null } or IStatedFieldsCommand { Selection: not null }
            ? "it states the fields it sets, and this connection writes the whole record: send the record without stating fields"
            : null;

    private static UpdateFieldChoice Stated(IReadOnlyList<string> sets, object record, IReadOnlyList<IField> fields, IReadOnlyList<IField> updatable)
    {
        if (sets.Count == 0)
            return Refused("it states no field to set");

        return Unusable(sets, record, fields) is { } unusable
            ? Refused(unusable)
            : new UpdateFieldChoice([.. updatable.Where(field => sets.Any(name => Named(field, name)))], null);
    }

    // FDW-8719: the columns, the datum types or all, as the selection states them, then the fields whose value the null handling writes.
    private static UpdateFieldChoice Selected(UpdateFieldSelection selection, object record, IReadOnlyList<IField> fields, IReadOnlyList<IField> updatable)
    {
        var chosen = Chosen(selection, record, fields, updatable);
        if (chosen.Problem is not null)
            return chosen;

        var written = chosen.Fields.Where(field => selection.NullHandling.Writes(ValueOf(record, field.Name))).ToList();
        return written.Count == 0
            ? Refused("it leaves nothing to write: every field it selects holds a null the null handling skips")
            : new UpdateFieldChoice(written, null);
    }

    /// <summary>
    /// Says which of <paramref name="updatable"/> a selection names, before its null handling is applied (FDW-8719): a connection that writes many records in
    /// one statement applies the null handling to each record, so it asks here which columns the selection names for its first record.
    /// </summary>
    /// <param name="selection">The selection.</param>
    /// <param name="record">A record of the write: an entity or a dictionary of column values.</param>
    /// <param name="fields">Every field of the container.</param>
    /// <param name="updatable">The container's fields an update may set.</param>
    /// <returns>The fields the selection names, or the problem.</returns>
    public static UpdateFieldChoice Chosen(UpdateFieldSelection selection, object record, IReadOnlyList<IField> fields, IReadOnlyList<IField> updatable)
    {
        if (selection.Problem() is { } problem)
            return Refused(problem);

        if (selection.DatumTypes.FirstOrDefault(name => !DatumTypes.All().Any(type => string.Equals(type.Name, name, StringComparison.OrdinalIgnoreCase))) is { } unknown)
            return Refused($"it selects the datum type '{unknown}', which is not a datum type");

        if (Unusable(selection.Columns, record, fields) is { } unusable)
            return Refused(unusable);

        var named = updatable.Where(field => Selects(selection, field, record)).ToList();
        return named.Count == 0
            ? Refused("it selects nothing to write: no updatable field matches its columns or datum types in its record")
            : new UpdateFieldChoice(named, null);
    }

    // A listed column is written whether or not its datum type is listed; a datum type's columns and all are written when the record carries them.
    private static bool Selects(UpdateFieldSelection selection, IField field, object record) =>
        selection.Columns.Any(name => Named(field, name))
        || ((selection.All || selection.DatumTypes.Any(type => string.Equals(field.Role.Name, type, StringComparison.OrdinalIgnoreCase))) && Carries(record, field.Name));

    // Says why a stated name cannot be written, or nothing when each is a field of the container its record carries.
    private static string? Unusable(IReadOnlyList<string> names, object record, IReadOnlyList<IField> fields)
    {
        foreach (var name in names)
        {
            if (!fields.Any(field => Named(field, name)))
                return $"it states '{name}', which is not a field of the container";
            if (!Carries(record, name))
                return $"it states '{name}', and its record does not carry it";
        }

        return null;
    }

    private static bool Named(IField field, string name) => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase);

    private static bool Carries(object record, string column) => RowValues.TryRead(record, column, out _, out _);

    // A column the record lacks reads as a null; only a field the record carries reaches this (Selects).
    private static object? ValueOf(object record, string column)
    {
        RowValues.TryRead(record, column, out var value, out _);
        return value;
    }

    private static UpdateFieldChoice Refused(string problem) => new([], problem);
}
