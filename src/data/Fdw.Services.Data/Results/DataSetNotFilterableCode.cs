using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Data.Results;

/// <summary>
/// A read filters a data set whose source does not filter (<c>SupportsPredicatePushdown</c> is off), and the platform cannot filter the source's rows
/// itself: the source's connection opens no cursor, or its rows have no field the filter compares (FDW-10312).
/// </summary>
/// <remarks>
/// Refused rather than served, because serving it would return rows the filter leaves out, or no rows for a field that is not there.
/// </remarks>
[TypeOption(typeof(DataServiceResultCodes), "DataSetNotFilterable", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DataSetNotFilterableCode : DataServiceResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DataSetNotFilterableCode"/> class.</summary>
    public DataSetNotFilterableCode()
        : base(20016, "DataSetNotFilterable",
            ResultSeverities.ByName("Error"),
            "Data set '{dataSet}' cannot be filtered: {reason}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the data set cannot be filtered: the message has their own data set and what its source lacks.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
