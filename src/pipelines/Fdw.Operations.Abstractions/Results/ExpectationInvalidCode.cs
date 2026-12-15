using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>An ExecutionMonitor evaluation's expectation members do not fit its expectation source (FDW-9502).</summary>
[TypeOption(typeof(OperationsResultCodes), "ExpectationInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ExpectationInvalidCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="ExpectationInvalidCode"/> class.</summary>
    public ExpectationInvalidCode()
        : base(
            20028,
            "ExpectationInvalid",
            ResultSeverities.ByName("Error"),
            "Evaluation '{Evaluation}': the expectation does not fit the source '{ExpectationSource}': {Reason}",
            isRetryable: false)
    {
    }
}
