using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Messages;

namespace Fdw.Commands.Data.SoftDeletes;

/// <summary>
/// Flags the rows the command's own filter selects by a key, found by an index seek on it and never by a scan: no marker and no source set. Every configuration
/// save and retire closes or deletes the current rows of one member this way (ConfigurationWriteCommand), so the write locks only that member's rows, whatever
/// the table's size (FDW-9487: round 10's deadlocks were writes whose plans scanned and waited on other members' rows). A filter with no indexed key fails
/// the write; it never falls back to a scan.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(SoftDeleteModes), "KeyMatches", RestrictToCurrentCompilation = true)]
public sealed class KeyMatchesSoftDeleteMode : SoftDeleteModeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="KeyMatchesSoftDeleteMode"/> class.
    /// </summary>
    public KeyMatchesSoftDeleteMode()
        : base("KeyMatches", "Flag the rows the command's filter selects by a key, found by an index seek", requiresMarker: false, seeksRows: true)
    {
    }

    /// <inheritdoc />
    public override IGenericMessage? Problem(SoftDeleteOptions options)
    {
        if (options.Marker is not null)
            return Problem("a key-matches soft delete takes no marker");
        return options.AbsentFromSource is not null || options.AbsentFromStage is not null ? Problem("a key-matches soft delete takes no source set") : null;
    }
}
