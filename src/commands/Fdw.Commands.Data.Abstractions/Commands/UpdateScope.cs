using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Rows;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>
/// The rule every update translator applies before it builds a statement (FDW-8698): an update never writes a field its read did not return.
/// </summary>
/// <remarks>
/// A read returns only the fields its datum types say (Metadata, Descriptive and DbKey only when asked for), so a record read and written back whole holds
/// defaults where the read withheld a field, and every such field was set to its default: an execution item's TenantId to the empty id on each state change.
/// So an update writes the fields it states (<see cref="IStatedFieldsCommand"/>); a record built only to update (<see cref="UpdateRecordAttribute"/>) writes the
/// fields it carries; any other record is written as it stands only when it carries no field a read withholds, and is refused otherwise, never written.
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
        if (command is IStatedFieldsCommand { Sets: { } sets })
            return Stated(sets, record, fields, updatable);

        if (record.GetType().IsDefined(typeof(UpdateRecordAttribute), inherit: false))
            return new UpdateFieldChoice(updatable, null);

        var withheld = updatable.Where(field => !field.Role.IsDefaultResult && Carries(record, field.Name)).Select(field => field.Name).ToList();
        return withheld.Count == 0
            ? new UpdateFieldChoice(updatable, null)
            : Refused($"it states no fields and its record carries {string.Join(", ", withheld)}, which a read returns only when asked for, so writing the record back could blank them: state the fields it sets");
    }

    /// <summary>
    /// Says why an update may not run on a connection that writes a whole record and cannot write only some of its fields, or nothing when it may.
    /// </summary>
    /// <param name="command">The update.</param>
    /// <returns>The problem, or <see langword="null"/> when the update states no fields.</returns>
    /// <remarks>Such a connection's reads return every field, so writing back what it read blanks nothing; a statement of fields it cannot keep is refused, never ignored.</remarks>
    public static string? WholeRecordProblem(IDataCommand command) =>
        command is IStatedFieldsCommand { Sets: not null }
            ? "it states the fields it sets, and this connection writes the whole record: send the record without stating fields"
            : null;

    private static UpdateFieldChoice Stated(IReadOnlyList<string> sets, object record, IReadOnlyList<IField> fields, IReadOnlyList<IField> updatable)
    {
        if (sets.Count == 0)
            return Refused("it states no field to set");

        foreach (var name in sets)
        {
            if (!fields.Any(field => Named(field, name)))
                return Refused($"it states '{name}', which is not a field of the container");
            if (!Carries(record, name))
                return Refused($"it states '{name}', and its record does not carry it");
        }

        return new UpdateFieldChoice([.. updatable.Where(field => sets.Any(name => Named(field, name)))], null);
    }

    private static bool Named(IField field, string name) => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase);

    private static bool Carries(object record, string column) => RowValues.TryRead(record, column, out _, out _);

    private static UpdateFieldChoice Refused(string problem) => new([], problem);
}
