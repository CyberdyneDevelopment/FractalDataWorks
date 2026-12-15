using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>
/// An HCL-LCL evaluation measures a fact that no subject it judges reports as a number, or is attached at a kind none of whose subjects reports that fact (FDW-9501).
/// </summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationFactNotReported", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationFactNotReportedCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationFactNotReportedCode"/> class.</summary>
    public EvaluationFactNotReportedCode()
        : base(
            20022,
            "EvaluationFactNotReported",
            ResultSeverities.ByName("Error"),
            "Evaluation '{Evaluation}': the fact '{Fact}' is not reported as a number by {Where}",
            isRetryable: false)
    {
    }
}
