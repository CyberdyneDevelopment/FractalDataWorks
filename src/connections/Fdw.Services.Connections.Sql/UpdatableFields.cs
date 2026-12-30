using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;

namespace Fdw.Services.Connections.Sql;

/// <summary>
/// The one rule for which fields an UPDATE may set, shared by every SQL connection's single-row and bulk update translators (FDW-9139).
/// </summary>
/// <remarks>
/// Each connection kept its own copy of this rule until FDW-9139, and PostgreSQL's had drifted: it left out the system-provided exclusion, so a field
/// the configuration marks system-provided (a DEFAULT-filled column) was written by a PostgreSQL update that carried it. One rule here means the
/// connections cannot differ again.
/// </remarks>
public static class UpdatableFields
{
    /// <summary>
    /// Returns the container's fields an update may set: every field except the primary key's columns and the identity, computed and system-provided
    /// columns.
    /// </summary>
    /// <param name="container">The container the update writes.</param>
    /// <returns>The fields an update may set, in the schema's order.</returns>
    /// <remarks>
    /// The primary key's columns are never in SET, with a filter or without one (FDW-6309): without a filter the key is the WHERE, and with one a record
    /// that carries its key would write that one key value onto every row the filter matches. Identity and computed columns cannot be written. A
    /// system-provided column (<see cref="IField.IsSystemProvided"/>: a DEFAULT such as newsequentialid() or a timestamp, an audit or version column) is
    /// the store's to fill, and <see cref="IField"/> states it is the flag a translator consults to keep a column out of an INSERT or UPDATE; writing a
    /// RowId there also breaks the child foreign keys of a version-on-write parent.
    /// </remarks>
    public static IReadOnlyList<IField> Of(IStorageContainer container)
    {
        var keyColumns = container.PrimaryKeyFieldNames();
        return [.. container.Schema.Fields.Where(field =>
            !keyColumns.Contains(field.Name, StringComparer.OrdinalIgnoreCase)
            && !field.IsIdentity
            && !field.IsComputed
            && !field.IsSystemProvided)];
    }
}
