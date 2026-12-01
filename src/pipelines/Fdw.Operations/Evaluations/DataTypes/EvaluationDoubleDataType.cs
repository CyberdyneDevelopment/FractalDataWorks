using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Nodes;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations;

/// <summary>A floating point number.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationDataTypes), "Double")]
public sealed class EvaluationDoubleDataType : EvaluationDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationDoubleDataType"/> class.</summary>
    public EvaluationDoubleDataType()
        : base("Double")
    {
    }

    /// <inheritdoc />
    public override object? Read(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <inheritdoc />
    public override JsonValue? Scalar(string text) => Read(text) is double number ? JsonValue.Create(number) : JsonValue.Create(text);
}
