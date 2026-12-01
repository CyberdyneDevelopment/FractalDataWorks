using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>Evaluation '{Evaluation}' has a parameter that cannot be used: {Reason}.</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationParameterInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationParameterInvalidCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationParameterInvalidCode"/> class.</summary>
    public EvaluationParameterInvalidCode()
        : base(
            20013,
            "EvaluationParameterInvalid",
            ResultSeverities.ByName("Error"),
            "Evaluation '{Evaluation}' has a parameter that cannot be used: {Reason}",
            isRetryable: false)
    {
    }
}
