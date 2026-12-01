using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>The {Escalation} consequence of evaluation '{Evaluation}' needs an escalation policy and the rule names none</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationPolicyMissing", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationPolicyMissingCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationPolicyMissingCode"/> class.</summary>
    public EvaluationPolicyMissingCode()
        : base(
            20004,
            "EvaluationPolicyMissing",
            ResultSeverities.ByName("Error"),
            "The {Escalation} consequence of evaluation '{Evaluation}' needs an escalation policy and the rule names none",
            isRetryable: false)
    {
    }
}
