using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>The host has no {Service}, so the notification rules of a Notify consequence cannot be sent.</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationNotifierUnavailable", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationNotifierUnavailableCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationNotifierUnavailableCode"/> class.</summary>
    public EvaluationNotifierUnavailableCode()
        : base(
            20009,
            "EvaluationNotifierUnavailable",
            ResultSeverities.ByName("Error"),
            "The host has no {Service}, so the notification rules of a Notify consequence cannot be sent",
            isRetryable: false)
    {
    }
}
