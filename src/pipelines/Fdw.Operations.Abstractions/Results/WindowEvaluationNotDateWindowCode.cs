using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>An ExecutionMonitor evaluation's window refers to an evaluation of another type than DateWindow (FDW-9502).</summary>
[TypeOption(typeof(OperationsResultCodes), "WindowEvaluationNotDateWindow", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WindowEvaluationNotDateWindowCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WindowEvaluationNotDateWindowCode"/> class.</summary>
    public WindowEvaluationNotDateWindowCode()
        : base(
            20029,
            "WindowEvaluationNotDateWindow",
            ResultSeverities.ByName("Error"),
            "Evaluation '{Evaluation}': its window evaluation '{Window}' is a {WindowType} evaluation, not a DateWindow",
            isRetryable: false)
    {
    }
}
