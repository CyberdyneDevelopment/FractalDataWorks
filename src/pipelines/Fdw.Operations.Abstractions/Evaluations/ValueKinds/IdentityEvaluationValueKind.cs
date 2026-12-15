using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>The Id of a row.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(EvaluationValueKinds), "Identity")]
public sealed class IdentityEvaluationValueKind : EvaluationValueKindBase
{
    /// <summary>Initializes a new instance of the <see cref="IdentityEvaluationValueKind"/> class.</summary>
    public IdentityEvaluationValueKind()
        : base("Identity", "The Id of a row, such as a run or a schedule.", typeof(Guid), Identity)
    {
    }
}
