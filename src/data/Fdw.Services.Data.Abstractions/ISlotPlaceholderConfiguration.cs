using System.Collections.Generic;

namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// A configuration some of whose fields may state <c>${name}</c> placeholders, which each copy of a host fills from its own slot file or
/// environment where the value is used (FDW-8433).
/// </summary>
/// <remarks>
/// The domain provider asks the declared fields only, fills them on a copy of the configuration, and hands the copy to the implementation. The
/// configuration it read keeps the text the row states, so a save of it writes the placeholder, never the filled value. Implement this explicitly
/// (and mark the property <c>[NotStored]</c>): it is not a column of the row.
/// </remarks>
public interface ISlotPlaceholderConfiguration
{
    /// <summary>Gets the fields that may state a placeholder, each bound to this instance.</summary>
    IReadOnlyList<SlotPlaceholderField> SlotPlaceholderFields { get; }

    /// <summary>Makes a copy of this configuration on which the declared fields can be filled without changing this one.</summary>
    /// <returns>A copy whose <see cref="SlotPlaceholderFields"/> read and write the copy.</returns>
    ISlotPlaceholderConfiguration CopyForSlotValues();
}
