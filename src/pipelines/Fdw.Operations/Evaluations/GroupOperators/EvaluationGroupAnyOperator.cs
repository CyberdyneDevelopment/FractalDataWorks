using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>At least one condition or group in it holds (Or).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationGroupOperators), "Disjunction")]
public sealed class EvaluationGroupAnyOperator : EvaluationGroupOperatorBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationGroupAnyOperator"/> class.</summary>
    public EvaluationGroupAnyOperator()
        : base("Disjunction", "Any")
    {
    }

    /// <inheritdoc />
    public override LogicalOperator Logical => LogicalOperator.Or;
}
