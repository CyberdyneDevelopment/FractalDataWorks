using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations;

/// <summary>A moment with its offset.</summary>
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
    public override object? Read(string text) => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var moment) ? moment : null;
}
