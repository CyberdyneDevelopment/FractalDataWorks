using System.Collections.Generic;
using System.Linq;

namespace Fdw.Commands.Data.Abstractions;

/// <summary>
/// The fields an update writes, chosen by column list, by datum type list or all, and what it does with a null value (FDW-8719). Applied by
/// <see cref="UpdateScope"/> in every translator.
/// </summary>
/// <remarks>
/// <para>
/// Columns and datum types together write the union. <c>All</c> writes every updatable column the record carries, stated on purpose: the caller owns
/// that the record is complete, so it is never refused for carrying a field a plain read withholds (FDW-8698). The null handling is required by the
/// constructor and has no default.
/// </para>
/// <para>
/// A selection states a choice, so it states something: a selection of no column, no datum type and not all, or of all together with a list, is refused.
/// So is one whose null handling is the collection's <c>NotFound</c> (a name that is neither Write nor Skip): nothing chooses a null handling for it.
/// </para>
/// </remarks>
public sealed class UpdateFieldSelection
{
    /// <summary>Initializes a new instance of the <see cref="UpdateFieldSelection"/> class.</summary>
    /// <param name="nullHandling">What the update does with a null value on its record.</param>
    /// <param name="columns">The columns written, or <see langword="null"/> when none is listed.</param>
    /// <param name="datumTypes">The names of the datum types whose columns are written, or <see langword="null"/> when none is listed.</param>
    /// <param name="all">Whether every updatable column the record carries is written.</param>
    public UpdateFieldSelection(UpdateNullHandlingBase nullHandling, IReadOnlyList<string>? columns = null, IReadOnlyList<string>? datumTypes = null, bool all = false)
    {
        NullHandling = nullHandling;
        Columns = columns ?? [];
        DatumTypes = datumTypes ?? [];
        All = all;
    }

    /// <summary>Gets what the update does with a null value on its record.</summary>
    public UpdateNullHandlingBase NullHandling { get; }

    /// <summary>Gets the columns written; empty when none is listed.</summary>
    public IReadOnlyList<string> Columns { get; }

    /// <summary>Gets the names of the datum types whose columns are written; empty when none is listed.</summary>
    public IReadOnlyList<string> DatumTypes { get; }

    /// <summary>Gets a value indicating whether every updatable column the record carries is written.</summary>
    public bool All { get; }

    /// <summary>Says what is wrong with how this selection is stated, or nothing when it is consistent.</summary>
    /// <returns>The problem, or <see langword="null"/>.</returns>
    public string? Problem()
    {
        if (ReferenceEquals(NullHandling, UpdateNullHandlings.NotFound))
            return "it states no null handling the platform has: say Write or Skip";
        if (All && (Columns.Count > 0 || DatumTypes.Count > 0))
            return "it selects all fields and also lists some: state one way";
        return !All && Columns.Count == 0 && DatumTypes.Count == 0 ? "it selects no column, no datum type and not all fields" : null;
    }

    /// <summary>Creates a selection of the listed columns.</summary>
    /// <param name="nullHandling">What the update does with a null value on its record.</param>
    /// <param name="columns">The columns written.</param>
    /// <returns>The selection.</returns>
    public static UpdateFieldSelection OfColumns(UpdateNullHandlingBase nullHandling, params string[] columns) => new(nullHandling, columns: columns);

    /// <summary>Creates a selection of every updatable column whose datum type is listed.</summary>
    /// <param name="nullHandling">What the update does with a null value on its record.</param>
    /// <param name="datumTypes">The datum type names, from <c>DatumTypes</c>.</param>
    /// <returns>The selection.</returns>
    public static UpdateFieldSelection OfDatumTypes(UpdateNullHandlingBase nullHandling, params string[] datumTypes) => new(nullHandling, datumTypes: datumTypes);

    /// <summary>Creates a selection of every updatable column the record carries.</summary>
    /// <param name="nullHandling">What the update does with a null value on its record.</param>
    /// <returns>The selection.</returns>
    public static UpdateFieldSelection OfAll(UpdateNullHandlingBase nullHandling) => new(nullHandling, all: true);
}
