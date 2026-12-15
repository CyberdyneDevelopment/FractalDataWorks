using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>An ExecutionMonitor evaluation's window refers to an evaluation that does not exist (FDW-9502).</summary>
[TypeOption(typeof(OperationsResultCodes), "WindowEvaluationNotFound", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WindowEvaluationNotFoundCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WindowEvaluationNotFoundCode"/> class.</summary>
    public WindowEvaluationNotFoundCode()
        : base(
            31011,
            "WindowEvaluationNotFound",
            ResultSeverities.ByName("Error"),
            "Evaluation '{Evaluation}': no evaluation has the Id {WindowEvaluationId} its window refers to",
            isRetryable: false)
    {
    }
}
