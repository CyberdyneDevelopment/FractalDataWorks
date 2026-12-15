using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A text.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationValueKinds), "Text")]
public sealed class TextEvaluationValueKind : EvaluationValueKindBase
{
    /// <summary>Initializes a new instance of the <see cref="TextEvaluationValueKind"/> class.</summary>
    public TextEvaluationValueKind()
        : base("Text", "A text, such as a result code or a name.", typeof(string), Textual)
    {
    }
}
