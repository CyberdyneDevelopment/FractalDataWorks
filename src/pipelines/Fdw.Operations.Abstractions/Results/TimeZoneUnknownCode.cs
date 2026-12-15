using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>A Date or DateWindow evaluation states a time zone the server does not know (FDW-9500).</summary>
[TypeOption(typeof(OperationsResultCodes), "TimeZoneUnknown", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class TimeZoneUnknownCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="TimeZoneUnknownCode"/> class.</summary>
    public TimeZoneUnknownCode()
        : base(
            20025,
            "TimeZoneUnknown",
            ResultSeverities.ByName("Error"),
            "Evaluation '{Evaluation}': the time zone '{TimeZone}' is not known on this server",
            isRetryable: false)
    {
    }
}
