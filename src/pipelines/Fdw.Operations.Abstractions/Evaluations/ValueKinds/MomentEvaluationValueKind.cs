using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A point in time.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationValueKinds), "Moment")]
public sealed class MomentEvaluationValueKind : EvaluationValueKindBase
{
    /// <summary>Initializes a new instance of the <see cref="MomentEvaluationValueKind"/> class.</summary>
    public MomentEvaluationValueKind()
        : base("Moment", "A point in time, with its offset.", typeof(DateTimeOffset), Ordered)
    {
    }
}
