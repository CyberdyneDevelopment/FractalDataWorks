using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Logging;
using Fdw.Messages;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Results;

namespace Fdw.Commands.Data.SoftDeletes;

/// <summary>
/// Flags the rows whose keys have no row in a stage the load filled batch by batch (FDW-4956): the end-of-run sweep of an <c>AbsentFromSource</c> load,
/// which never holds every row. It is built by the load, never stated by one.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(SoftDeleteModes), "AbsentFromStage", RestrictToCurrentCompilation = true)]
public sealed class AbsentFromStageSoftDeleteMode : SoftDeleteModeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AbsentFromStageSoftDeleteMode"/> class.
    /// </summary>
    public AbsentFromStageSoftDeleteMode()
        : base("AbsentFromStage", "Flag the rows whose keys have no row in the load's stage", requiresMarker: false, seeksRows: false)
    {
    }

    /// <inheritdoc />
    public override bool NeedsSourceSet => true;

    /// <inheritdoc />
    /// <remarks>
    /// Why an expected count of at least one: a stage that is empty, or holds fewer rows than were appended, would make every target row look gone. The
    /// translator compares the count with the stage in the same batch as the sweep.
    /// </remarks>
    [ReturnsResultCodes(22083, 22086)]
    [ReturnsResultCodeRange(22089, 22094)]
    public override IGenericMessage? Problem(SoftDeleteOptions options)
    {
        if (options.Marker is not null)
            return SoftDeleteOptionsLog<AbsentFromStageSoftDeleteMode>.MarkerNotTaken(NullLogger<AbsentFromStageSoftDeleteMode>.Instance, Name);
        if (options.AbsentFromSource is not null)
            return SoftDeleteOptionsLog<AbsentFromStageSoftDeleteMode>.SourceSetGivenForStage(NullLogger<AbsentFromStageSoftDeleteMode>.Instance);
        if (options.AbsentFromStage is not { } staged)
            return SoftDeleteOptionsLog<AbsentFromStageSoftDeleteMode>.StageMissing(NullLogger<AbsentFromStageSoftDeleteMode>.Instance);
        if (staged.Stage is null)
            return SoftDeleteOptionsLog<AbsentFromStageSoftDeleteMode>.StageContainerMissing(NullLogger<AbsentFromStageSoftDeleteMode>.Instance);
        if (string.IsNullOrWhiteSpace(staged.StageKeyColumn))
            return SoftDeleteOptionsLog<AbsentFromStageSoftDeleteMode>.StageKeyColumnUnnamed(NullLogger<AbsentFromStageSoftDeleteMode>.Instance);
        if (string.IsNullOrWhiteSpace(staged.StageKey))
            return SoftDeleteOptionsLog<AbsentFromStageSoftDeleteMode>.StageKeyMissing(NullLogger<AbsentFromStageSoftDeleteMode>.Instance);
        if (staged.KeyColumns.Count == 0 || staged.KeyColumns.Any(string.IsNullOrWhiteSpace))
            return SoftDeleteOptionsLog<AbsentFromStageSoftDeleteMode>.StagedKeysMissing(NullLogger<AbsentFromStageSoftDeleteMode>.Instance);
        return staged.ExpectedRows < 1
            ? SoftDeleteOptionsLog<AbsentFromStageSoftDeleteMode>.StagedRowsMissing(NullLogger<AbsentFromStageSoftDeleteMode>.Instance, staged.ExpectedRows)
            : null;
    }
}
