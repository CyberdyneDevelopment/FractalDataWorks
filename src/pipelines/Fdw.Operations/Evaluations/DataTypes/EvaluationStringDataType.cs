using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations;

/// <summary>Text.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationDataTypes), "String")]
public sealed class EvaluationStringDataType : EvaluationDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationStringDataType"/> class.</summary>
    public EvaluationStringDataType()
        : base("String")
    {
    }

    /// <inheritdoc />
    public override object? Read(string text) => text;
}
