using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations;

/// <summary>A duration.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationDataTypes), "TimeSpan")]
public sealed class EvaluationTimeSpanDataType : EvaluationDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationTimeSpanDataType"/> class.</summary>
    public EvaluationTimeSpanDataType()
        : base("TimeSpan")
    {
    }

    /// <inheritdoc />
    public override object? Read(string text) => TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var span) ? span : null;
}
