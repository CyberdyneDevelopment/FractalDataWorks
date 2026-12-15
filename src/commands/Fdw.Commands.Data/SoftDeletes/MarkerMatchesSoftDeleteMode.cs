using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Messages;

namespace Fdw.Commands.Data.SoftDeletes;

/// <summary>Flags the rows whose marker column equals the marker value.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(SoftDeleteModes), "MarkerMatches", RestrictToCurrentCompilation = true)]
public sealed class MarkerMatchesSoftDeleteMode : SoftDeleteModeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MarkerMatchesSoftDeleteMode"/> class.
    /// </summary>
    public MarkerMatchesSoftDeleteMode()
        : base("MarkerMatches", "Flag the rows whose marker column equals the marker value", requiresMarker: true, seeksRows: false)
    {
    }

    /// <inheritdoc />
    public override IGenericMessage? Problem(SoftDeleteOptions options)
    {
        if (options.AbsentFromSource is not null || options.AbsentFromStage is not null)
            return Problem("a marker-matches soft delete takes no source set");
        return options.Marker is null || string.IsNullOrWhiteSpace(options.Marker.Column) || options.Marker.Value is null
            ? Problem("a marker-matches soft delete names a marker column and a marker value")
            : null;
    }

    /// <inheritdoc />
    public override IReadOnlyList<SoftDeleteMarker> Conditions(SoftDeleteOptions options)
        => options.Marker is { } marker ? [marker] : [];
}
