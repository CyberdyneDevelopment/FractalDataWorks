using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>An evaluation was attached to a subject that does not exist: no {Kind} '{Subject}' is current (FDW-6221).</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationSubjectNotFound", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationSubjectNotFoundCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationSubjectNotFoundCode"/> class.</summary>
    public EvaluationSubjectNotFoundCode()
        : base(
            31005,
            "EvaluationSubjectNotFound",
            ResultSeverities.ByName("Error"),
            "No {Kind} '{Subject}' was found, so evaluation '{Evaluation}' cannot be attached to it",
            isRetryable: false)
    {
    }
}
