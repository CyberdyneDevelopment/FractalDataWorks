using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>An evaluation is attached at a kind whose subjects its type does not judge (FDW-9546).</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationSubjectNotJudged", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationSubjectNotJudgedCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationSubjectNotJudgedCode"/> class.</summary>
    public EvaluationSubjectNotJudgedCode()
        : base(
            20021,
            "EvaluationSubjectNotJudged",
            ResultSeverities.ByName("Error"),
            "Evaluation '{Evaluation}' of type '{EvaluationType}' cannot be attached at {SubjectKind}: its type judges {Judges}, which are reported at {AttachesAt}",
            isRetryable: false)
    {
    }
}
