using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>Every condition and group in it holds (And).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationGroupOperators), "Conjunction")]
public sealed class EvaluationGroupAllOperator : EvaluationGroupOperatorBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationGroupAllOperator"/> class.</summary>
    public EvaluationGroupAllOperator()
        : base("Conjunction", "All")
    {
    }

    /// <inheritdoc />
    public override LogicalOperator Logical => LogicalOperator.And;
}
