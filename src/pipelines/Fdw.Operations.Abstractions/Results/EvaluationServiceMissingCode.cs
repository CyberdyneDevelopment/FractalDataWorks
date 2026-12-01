using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>The host registered no {Service}, so the {Escalation} consequence of evaluation '{Evaluation}' cannot act</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationServiceMissing", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationServiceMissingCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationServiceMissingCode"/> class.</summary>
    public EvaluationServiceMissingCode()
        : base(
            60002,
            "EvaluationServiceMissing",
            ResultSeverities.ByName("Error"),
            "The host registered no {Service}, so the {Escalation} consequence of evaluation '{Evaluation}' cannot act",
            isRetryable: false)
    {
    }
}
