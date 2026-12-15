using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>Evaluation '{Evaluation}' does not exist.</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationNotFound", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationNotFoundCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationNotFoundCode"/> class.</summary>
    public EvaluationNotFoundCode()
        : base(
            31003,
            "EvaluationNotFound",
            ResultSeverities.ByName("Error"),
            "Evaluation '{Evaluation}' does not exist",
            isRetryable: false)
    {
    }
}
