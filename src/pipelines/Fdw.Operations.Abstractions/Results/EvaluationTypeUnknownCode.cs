using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>Evaluation '{Evaluation}' has the type '{Type}', which is not one of the evaluation types</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationTypeUnknown", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationTypeUnknownCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationTypeUnknownCode"/> class.</summary>
    public EvaluationTypeUnknownCode()
        : base(
            20006,
            "EvaluationTypeUnknown",
            ResultSeverities.ByName("Error"),
            "Evaluation '{Evaluation}' has the type '{Type}', which is not one of the evaluation types",
            isRetryable: false)
    {
    }
}
