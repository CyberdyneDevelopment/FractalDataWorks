using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.Abstractions.Results;

/// <summary>
/// Two dates were to be compared, and one carries a time zone offset while the other carries none.
/// </summary>
/// <remarks>
/// 21005 is the next number of this collection's validation band, so the answer is a 400: the filter, or the data it reads, has to change. Which moment
/// the date without an offset is cannot be known, so the comparison is refused and no time zone is filled in (FDW-10361). The message gives the field and
/// never the values.
/// </remarks>
[TypeOption(typeof(DataStoresResultCodes), "DateOffsetsDiffer", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DateOffsetsDifferCode : DataStoresResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DateOffsetsDifferCode"/> class.</summary>
    public DateOffsetsDifferCode()
        : base(21005, "DateOffsetsDiffer", ResultSeverities.ByName("Error"),
            "The dates of field '{Field}' cannot be compared ({Comparison}): one has a time zone offset and another has none, and no time zone is assumed. Give both an offset or neither; "
            + "in a pipeline, a reference to a run parameter can state a zone, as in 'LastSuccessfulRun in America/Chicago'",
            isRetryable: false)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
