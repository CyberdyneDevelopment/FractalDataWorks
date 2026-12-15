using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A whole number of things.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationValueKinds), "Count")]
public sealed class CountEvaluationValueKind : EvaluationValueKindBase
{
    /// <summary>Initializes a new instance of the <see cref="CountEvaluationValueKind"/> class.</summary>
    public CountEvaluationValueKind()
        : base("Count", "A whole number of things, such as rows or runs.", typeof(long), Ordered, value => Convert.ToDouble(value, CultureInfo.InvariantCulture))
    {
    }
}
