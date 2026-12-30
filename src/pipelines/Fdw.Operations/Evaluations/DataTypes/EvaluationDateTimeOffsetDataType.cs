using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>A moment with its offset. A text without an offset is not one.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationDataTypes), "DateTimeOffset")]
public sealed class EvaluationDateTimeOffsetDataType : EvaluationDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationDateTimeOffsetDataType"/> class.</summary>
    public EvaluationDateTimeOffsetDataType()
        : base("DateTimeOffset")
    {
    }

    /// <inheritdoc />
    public override object? Read(string text) => DateText.WithOffset(text);
}
