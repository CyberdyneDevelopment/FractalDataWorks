using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>Evaluation '{Evaluation}' judges {EvaluationKind} subjects but is attached to a {Kind}</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationSubjectKindMismatch", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationSubjectKindMismatchCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationSubjectKindMismatchCode"/> class.</summary>
    public EvaluationSubjectKindMismatchCode()
        : base(
            20008,
            "EvaluationSubjectKindMismatch",
            ResultSeverities.ByName("Error"),
            "Evaluation '{Evaluation}' judges {EvaluationKind} subjects but is attached to a {Kind}",
            isRetryable: false)
    {
    }
}
