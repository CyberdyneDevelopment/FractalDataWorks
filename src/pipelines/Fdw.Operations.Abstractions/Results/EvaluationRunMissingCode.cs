using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>The {Escalation} consequence of evaluation '{Evaluation}' acts on a run, but the subject reported none</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationRunMissing", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationRunMissingCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationRunMissingCode"/> class.</summary>
    public EvaluationRunMissingCode()
        : base(
            20003,
            "EvaluationRunMissing",
            ResultSeverities.ByName("Error"),
            "The {Escalation} consequence of evaluation '{Evaluation}' acts on a run, but the subject reported none",
            isRetryable: false)
    {
    }
}
