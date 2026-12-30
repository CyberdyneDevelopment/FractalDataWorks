using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Logging;
using Fdw.Messages;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Results;

namespace Fdw.Commands.Data.SoftDeletes;

/// <summary>Flags the rows whose keys are absent from a source set (rows that disappeared from the source).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(SoftDeleteModes), "AbsentFromSource", RestrictToCurrentCompilation = true)]
public sealed class AbsentFromSourceSoftDeleteMode : SoftDeleteModeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AbsentFromSourceSoftDeleteMode"/> class.
    /// </summary>
    public AbsentFromSourceSoftDeleteMode()
        : base("AbsentFromSource", "Flag the rows whose keys are absent from the source set", requiresMarker: false, seeksRows: false)
    {
    }

    /// <inheritdoc />
    public override bool NeedsSourceSet => true;

    /// <inheritdoc />
    [ReturnsResultCodes(22083, 22085)]
    [ReturnsResultCodeRange(22087, 22088)]
    public override IGenericMessage? Problem(SoftDeleteOptions options)
    {
        if (options.Marker is not null)
            return SoftDeleteOptionsLog<AbsentFromSourceSoftDeleteMode>.MarkerNotTaken(NullLogger<AbsentFromSourceSoftDeleteMode>.Instance, Name);
        if (options.AbsentFromStage is not null)
            return SoftDeleteOptionsLog<AbsentFromSourceSoftDeleteMode>.StageNotTaken(NullLogger<AbsentFromSourceSoftDeleteMode>.Instance);
        if (options.AbsentFromSource is null)
            return SoftDeleteOptionsLog<AbsentFromSourceSoftDeleteMode>.SourceSetMissing(NullLogger<AbsentFromSourceSoftDeleteMode>.Instance);
        return options.AbsentFromSource.KeyColumns.Count == 0
            ? SoftDeleteOptionsLog<AbsentFromSourceSoftDeleteMode>.SourceSetKeysMissing(NullLogger<AbsentFromSourceSoftDeleteMode>.Instance)
            : null;
    }
}
