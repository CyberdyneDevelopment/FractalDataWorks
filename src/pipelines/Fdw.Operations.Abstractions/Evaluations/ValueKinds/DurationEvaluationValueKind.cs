using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A length of time.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationValueKinds), "Duration")]
public sealed class DurationEvaluationValueKind : EvaluationValueKindBase
{
    /// <summary>Initializes a new instance of the <see cref="DurationEvaluationValueKind"/> class.</summary>
    public DurationEvaluationValueKind()
        : base("Duration", "A length of time, such as how long a run took.", typeof(TimeSpan), Ordered, value => ((TimeSpan)value).TotalMilliseconds)
    {
    }
}
