using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Commands.Data.SoftDeletes;

/// <summary>A way of choosing the rows a soft delete flags.</summary>
[ReturnsResultCodeRange(20000, 29999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface ISoftDeleteMode : ITypeOption<int, SoftDeleteModeBase>
{
    /// <summary>
    /// Gets a value indicating whether this mode selects rows by a marker column and value: a marker is required
    /// when true and refused when false.
    /// </summary>
    bool RequiresMarker { get; }

    /// <summary>
    /// Gets a value indicating whether this mode flags the rows whose keys are absent from a source set, which a connection
    /// must stage to compare against: refused by a kind that cannot.
    /// </summary>
    bool NeedsSourceSet { get; }

    /// <summary>
    /// Gets a value indicating whether a connection finds the rows this mode flags by an index seek on the filter's key and never by a scan, so the write locks
    /// only the rows of what it changes, whatever the table's size (FDW-9487). A connection that can state it does (MsSql: <c>WITH (FORCESEEK)</c>); a seek with
    /// no index to seek on fails the write, it never falls back to a scan. MsSql leaves only the key open to the seek, so the key requires an index that is not
    /// filtered on a true/false column (FDW-10108).
    /// </summary>
    bool SeeksRows { get; }

    /// <summary>Describes the first thing wrong with the options for this mode, or returns <see langword="null"/> when they suit it.</summary>
    /// <param name="options">The options being checked.</param>
    /// <returns>The reason, as a message, or <see langword="null"/>.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    IGenericMessage? Problem(SoftDeleteOptions options);

    /// <summary>
    /// Gets the column-equals-value conditions this mode adds to the rows the command's own filter selects: a marker mode adds its
    /// marker, the others add none.
    /// </summary>
    /// <param name="options">The options carrying the mode's inputs.</param>
    /// <returns>The conditions, none for a mode that adds none.</returns>
    IReadOnlyList<SoftDeleteMarker> Conditions(SoftDeleteOptions options);
}
