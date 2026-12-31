using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Logging;
using Fdw.Messages;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Results;

namespace Fdw.Commands.Data.SoftDeletes;

/// <summary>Flags the rows the command's own filter matches: no marker and no source set.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(SoftDeleteModes), "FilterMatches", RestrictToCurrentCompilation = true)]
public sealed class FilterMatchesSoftDeleteMode : SoftDeleteModeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FilterMatchesSoftDeleteMode"/> class.
    /// </summary>
    public FilterMatchesSoftDeleteMode()
        : base("FilterMatches", "Flag the rows the command's filter matches", requiresMarker: false, seeksRows: false)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(22083, 22084)]
    public override IGenericMessage? Problem(SoftDeleteOptions options)
    {
        if (options.Marker is not null)
            return SoftDeleteOptionsLog<FilterMatchesSoftDeleteMode>.MarkerNotTaken(NullLogger<FilterMatchesSoftDeleteMode>.Instance, Name);
        return options.AbsentFromSource is not null || options.AbsentFromStage is not null ? SoftDeleteOptionsLog<FilterMatchesSoftDeleteMode>.SourceSetNotTaken(NullLogger<FilterMatchesSoftDeleteMode>.Instance, Name) : null;
    }
}
