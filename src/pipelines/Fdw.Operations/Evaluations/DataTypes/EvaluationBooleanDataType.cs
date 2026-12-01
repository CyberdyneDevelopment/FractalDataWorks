using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations;

/// <summary>A boolean.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationDataTypes), "Boolean")]
public sealed class EvaluationBooleanDataType : EvaluationDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationBooleanDataType"/> class.</summary>
    public EvaluationBooleanDataType()
        : base("Boolean")
    {
    }

    /// <inheritdoc />
    public override object? Read(string text) => bool.TryParse(text, out var flag) ? flag : null;

    /// <inheritdoc />
    public override JsonValue? Scalar(string text) => Read(text) is bool flag ? JsonValue.Create(flag) : JsonValue.Create(text);
}
