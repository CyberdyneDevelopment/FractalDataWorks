using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Data.Results;

/// <summary>
/// A data set of a tenant reads a data store, a connection or a data set that another tenant or the platform owns.
/// </summary>
/// <remarks>
/// Whoever reads the data set gets the rows its sources hold, so a tenant's data set is run only over sources of that tenant and over the data sets the
/// platform shares. The reason names the source as the data set states it, and not whose it is. A validation code, because only those carry their reason
/// to the caller. HTTP 400.
/// </remarks>
[TypeOption(typeof(DataServiceResultCodes), "DataSetSourceNotOwn", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DataSetSourceNotOwnCode : DataServiceResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DataSetSourceNotOwnCode"/> class.</summary>
    public DataSetSourceNotOwnCode()
        : base(20017, "DataSetSourceNotOwn",
            ResultSeverities.ByName("Error"),
            "Data set '{dataSet}' reads the {kind} '{source}', which is not one its organization may read",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
