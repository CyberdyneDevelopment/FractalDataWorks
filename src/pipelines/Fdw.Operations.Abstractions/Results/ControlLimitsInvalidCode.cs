using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>An HCL-LCL evaluation's control limits do not fit its limit source (FDW-9501).</summary>
[TypeOption(typeof(OperationsResultCodes), "ControlLimitsInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ControlLimitsInvalidCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="ControlLimitsInvalidCode"/> class.</summary>
    public ControlLimitsInvalidCode()
        : base(
            20027,
            "ControlLimitsInvalid",
            ResultSeverities.ByName("Error"),
            "Evaluation '{Evaluation}': the control limits do not fit the limit source '{LimitSource}': {Reason}",
            isRetryable: false)
    {
    }
}
