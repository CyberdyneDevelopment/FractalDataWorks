using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>'{Kind}' is not a kind of subject an evaluation can be attached to</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationSubjectKindUnknown", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationSubjectKindUnknownCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationSubjectKindUnknownCode"/> class.</summary>
    public EvaluationSubjectKindUnknownCode()
        : base(
            20007,
            "EvaluationSubjectKindUnknown",
            ResultSeverities.ByName("Error"),
            "'{Kind}' is not a kind of subject an evaluation can be attached to",
            isRetryable: false)
    {
    }
}
