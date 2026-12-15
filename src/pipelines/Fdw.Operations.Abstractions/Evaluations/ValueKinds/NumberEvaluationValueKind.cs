using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A number with a fraction.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationValueKinds), "Number")]
public sealed class NumberEvaluationValueKind : EvaluationValueKindBase
{
    /// <summary>Initializes a new instance of the <see cref="NumberEvaluationValueKind"/> class.</summary>
    public NumberEvaluationValueKind()
        : base("Number", "A number with a fraction, such as a percentage or a mean.", typeof(double), Ordered, value => Convert.ToDouble(value, CultureInfo.InvariantCulture))
    {
    }
}
