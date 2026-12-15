using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>Evaluation '{Evaluation}' is not valid: {Reason}</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationInvalidCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationInvalidCode"/> class.</summary>
    public EvaluationInvalidCode()
        : base(
            20012,
            "EvaluationInvalid",
            ResultSeverities.ByName("Error"),
            "Evaluation '{Evaluation}' is not valid: {Reason}",
            isRetryable: false)
    {
    }
}
