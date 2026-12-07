using System;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>
/// What an update does with a column whose value on its record is null (FDW-8719): it writes the null, or leaves the column unwritten.
/// </summary>
/// <remarks>
/// <para>
/// Each option answers for itself whether a value is written, so no caller switches on a name. An update states one with its field selection
/// (<see cref="UpdateFieldSelection"/>) and there is no default: the caller decides whether a null means "set it to null" or "not filled".
/// </para>
/// <para>
/// A null on a record cannot tell those two apart, and a field a read withheld that is not nullable holds its default (an empty id, 0), not a null.
/// So skipping nulls is not what keeps a withheld field from being blanked: the column and datum type choices of the selection are.
/// </para>
/// </remarks>
public abstract class UpdateNullHandlingBase
{
    /// <summary>Initializes a new instance of the <see cref="UpdateNullHandlingBase"/> class.</summary>
    /// <param name="id">Unique identifier of this null handling.</param>
    /// <param name="name">Name of this null handling (must match its TypeOption attribute).</param>
    protected UpdateNullHandlingBase(int id, string name)
    {
        Id = id;
        Name = name;
    }

    /// <summary>Gets the unique identifier of this null handling.</summary>
    public int Id { get; }

    /// <summary>Gets the name of this null handling.</summary>
    public string Name { get; }

    /// <summary>Says whether an update writes a column whose value on the record is <paramref name="value"/>.</summary>
    /// <param name="value">The column's value on the record.</param>
    /// <returns><see langword="true"/> to write the column, <see langword="false"/> to leave it unwritten.</returns>
    public abstract bool Writes(object? value);

    /// <summary>Says whether <paramref name="value"/> is a null: no value, or the database null a dictionary row can hold.</summary>
    /// <param name="value">A column's value on a record.</param>
    /// <returns><see langword="true"/> for a null.</returns>
    protected static bool IsNull(object? value) => value is null || value is DBNull;
}
