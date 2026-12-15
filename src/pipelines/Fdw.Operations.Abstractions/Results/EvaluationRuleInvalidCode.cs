using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Results;

/// <summary>Rule {Rule} of evaluation '{Evaluation}' is not valid: {Reason}</summary>
[TypeOption(typeof(OperationsResultCodes), "EvaluationRuleInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EvaluationRuleInvalidCode : OperationsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationRuleInvalidCode"/> class.</summary>
    public EvaluationRuleInvalidCode()
        : base(
            20005,
            "EvaluationRuleInvalid",
            ResultSeverities.ByName("Error"),
            "Rule {Rule} of evaluation '{Evaluation}' is not valid: {Reason}",
            isRetryable: false)
    {
    }
}
