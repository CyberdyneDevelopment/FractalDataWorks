using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Yes or no.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationValueKinds), "Flag")]
public sealed class FlagEvaluationValueKind : EvaluationValueKindBase
{
    /// <summary>Initializes a new instance of the <see cref="FlagEvaluationValueKind"/> class.</summary>
    public FlagEvaluationValueKind()
        : base("Flag", "Yes or no, such as whether a run started.", typeof(bool), Identity)
    {
    }
}
